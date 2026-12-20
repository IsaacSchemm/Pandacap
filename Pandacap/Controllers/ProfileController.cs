using Azure.Storage.Blobs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Pandacap.ActivityPub.Models;
using Pandacap.ActivityPub.Outbox.Interfaces;
using Pandacap.ActivityPub.Services.Interfaces;
using Pandacap.ATProto.FollowerEnumeration.Interfaces;
using Pandacap.ATProto.Models;
using Pandacap.Configuration;
using Pandacap.Constants;
using Pandacap.Database;
using Pandacap.Extensions;
using Pandacap.Ingestion.Interfaces;
using Pandacap.Models;
using Pandacap.PlatformLinks.Interfaces;
using Pandacap.UI.Badges;
using Pandacap.UI.Elements;
using Pandacap.UI.Lists;
using Pandacap.VectorSearch.Interfaces;
using System.Diagnostics;
using System.Net;
using System.Text;

namespace Pandacap.Controllers
{
    public class ProfileController(
        IATProtoFeedRefresher atProtoFeedRefresher,
        BlobServiceClient blobServiceClient,
        IBlueskyFollowerService blueskyFollowerService,
        IDeliveryInboxCollector deliveryInboxCollector,
        IFeedRefresher feedRefresher,
        IActivityPubCommunicationPrerequisites keyProvider,
        IMemoryCache memoryCache,
        IPlatformLinkProvider platformLinkProvider,
        IActivityPubProfileTranslator profileTranslator,
        IActivityPubRelationshipTranslator relationshipTranslator,
        IVectorSearchIndexClient vectorSearchIndexClient,
        PandacapDbContext pandacapDbContext,
        UserManager<IdentityUser> userManager) : Controller
    {
        private async Task<ActivityPubProfile> GetActivityPubProfileAsync(
            CancellationToken cancellationToken)
        {
            string key = await keyProvider.GetPublicKeyAsync(cancellationToken);

            var avatar = await pandacapDbContext.Avatars.FirstOrDefaultAsync(cancellationToken);

            return new ActivityPubProfile(
                avatars: avatar == null
                    ? []
                    : [new(
                        avatar.ContentType,
                        $"https://{DeploymentInformation.ActivityPubHostname}/Blobs/Avatar/{avatar.Id}")],
                links: [],
                publicKeyPem: key,
                username: ActivityPubHostInformation.Username,
                summaryHtml: $"<p>Hosted by <a href='{UserAgentInformation.WebsiteUrl}'>{WebUtility.HtmlEncode(UserAgentInformation.ApplicationName)}</a>.</p>");
        }

        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            string? userId = userManager.GetUserId(User);

            if (Request.IsActivityPub())
            {
                return Content(
                    profileTranslator.BuildProfile(
                        await GetActivityPubProfileAsync(cancellationToken)),
                    "application/activity+json",
                    Encoding.UTF8);
            }

            async Task<ProfileViewModel> buildModel()
            {
                var artwork = await pandacapDbContext.Posts
                    .Where(post => post.Type == Post.PostType.Artwork)
                    .OrderByDescending(post => post.PublishedTime)
                    .Take(8)
                    .ToListAsync(cancellationToken);

                var textPosts = await pandacapDbContext.Posts
                    .Where(post => post.Type == Post.PostType.StatusUpdate
                        || post.Type == Post.PostType.JournalEntry
                        || post.Type == Post.PostType.Link)
                    .OrderByDescending(post => post.PublishedTime)
                    .Take(5)
                    .ToListAsync(cancellationToken);

                return new ProfileViewModel
                {
                    PlatformLinks = await platformLinkProvider.GetProfileLinksAsync().ToListAsync(cancellationToken),
                    RecentArtwork = artwork,
                    RecentTextPosts = textPosts,
                    FollowingCount = await EnumeratePublicFollowsAsync().CountAsync(cancellationToken),
                    VectorSearchEnabled = vectorSearchIndexClient.VectorSearchEnabled
                };
            }

            async Task<ProfileViewModel> getModel()
            {
                if (User.Identity?.IsAuthenticated == true)
                    return await buildModel();

                string key = "91c08670-24f2-4160-8a27-a4108b657c42";

                if (memoryCache.TryGetValue(key, out var found) && found is ProfileViewModel vm)
                    return vm;

                var model = await buildModel();
                return memoryCache.Set(key, model, DateTimeOffset.UtcNow.AddMinutes(10));
            }

            return View(await getModel());
        }

        public async Task<IActionResult> Search(string? q, Guid? next, int? count, CancellationToken cancellationToken)
        {
            var query = q?.Split(" ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];

            var posts = await pandacapDbContext.Posts 
                .OrderByDescending(d => d.PublishedTime)
                .AsAsyncEnumerable()
                .SkipUntil(d => d.Id == next || next == null)
                .Where(d =>
                {
                    if (q == null)
                        return true;

                    if (q.StartsWith('#'))
                        return d.Tags.Contains(q[1..], StringComparer.InvariantCultureIgnoreCase);

                    IEnumerable<string> getKeywords()
                    {
                        yield return $"{d.Id}";

                        if (d.Title != null)
                            foreach (string keyword in d.Title.Split(" ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                                yield return keyword;

                        foreach (string tag in d.Tags)
                            yield return tag;
                    }

                    return query.All(q => getKeywords().Contains(q, StringComparer.InvariantCultureIgnoreCase));
                })
                .AsListPage(count ?? 20, cancellationToken);

            return View("List", new ListViewModel
            {
                Title = "Search",
                Q = q,
                Items = posts.Current,
                Next = posts.Next
            });
        }

        [EnableRateLimiting("vectorSearch")]
        public async Task<IActionResult> VectorSearch(string q, int? index, int? count, CancellationToken cancellationToken)
        {
            if (q.Length > 50)
                return StatusCode((int)HttpStatusCode.RequestEntityTooLarge);

            int skip = index ?? 0;
            int take = count ?? 20;

            var posts = await vectorSearchIndexClient
                .GetResultsAsync(q, skip)
                .Take(take)
                .SelectMany(e => pandacapDbContext.Posts
                    .Where(p => p.Id == e.Document.Id)
                    .AsAsyncEnumerable()
                    .Select(p => new VectorSearchResultViewModel(
                        Post: p,
                        Score: e.Score)))
                .ToListAsync(cancellationToken);

            return View(new VectorSearchViewModel
            {
                Q = q,
                Skip = skip,
                Items = posts
            });
        }

        [Authorize]
        public async Task IndexAll(CancellationToken cancellationToken)
        {
            await vectorSearchIndexClient.IndexAllAsync(
                pandacapDbContext.Posts
                    .OrderByDescending(p => p.PublishedTime)
                    .AsAsyncEnumerable(),
                cancellationToken);
        }

        private Task<HashSet<string>> GetProblemInboxesAsync(CancellationToken cancellationToken)
        {
            var weekAgo = DateTime.UtcNow.AddDays(-1);

            return pandacapDbContext.ActivityPubOutboundActivities
                .Where(a => a.StoredAt < weekAgo)
                .Select(a => a.Inbox)
                .ToHashSetAsync(cancellationToken);
        }

        [Authorize]
        public async Task<IActionResult> Followers(CancellationToken cancellationToken)
        {
            var activityPubFollowers = await pandacapDbContext.ActivityPubFollowers
                .OrderByDescending(f => f.AddedAt)
                .ToListAsync(cancellationToken);

            var did = await pandacapDbContext.Posts
                .OrderByDescending(post => post.PublishedTime)
                .Where(post => post.BlueskyDID != null)
                .Select(post => post.BlueskyDID)
                .FirstAsync(cancellationToken);

            var atProtoFollowers = did == null
                ? []
                : await blueskyFollowerService
                    .GetFollowersAsync(did)
                    .ToListAsync(cancellationToken);

            return View(new FollowerViewModel
            {
                Followers = [.. activityPubFollowers, .. atProtoFollowers],
                ProblemInboxes = await GetProblemInboxesAsync(cancellationToken)
            });
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgetFollower(string id, CancellationToken cancellationToken)
        {
            await foreach (var follower in pandacapDbContext.ActivityPubFollowers.Where(f => f.ActorId == id).AsAsyncEnumerable())
                pandacapDbContext.ActivityPubFollowers.Remove(follower);

            await pandacapDbContext.SaveChangesAsync(cancellationToken);

            return RedirectToAction(nameof(Followers));
        }

        public IActionResult Following()
        {
            return RedirectToAction(nameof(FollowingAndFeeds));
        }

        [Authorize]
        public async Task<IActionResult> UpdateFollow(
            string id,
            CancellationToken cancellationToken)
        {
            var follow = await pandacapDbContext.ActivityPubFollows
                .Where(f => f.ActorId == id)
                .FirstOrDefaultAsync(cancellationToken);

            return View(follow);
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateFollow(
            string id,
            bool ignoreImages,
            bool includeImageShares,
            bool includeTextShares,
            CancellationToken cancellationToken)
        {
            await foreach (var follow in pandacapDbContext.ActivityPubFollows
                .Where(f => f.ActorId == id)
                .AsAsyncEnumerable())
            {
                follow.IgnoreImages = ignoreImages;
                follow.IncludeImageShares = includeImageShares;
                follow.IncludeTextShares = includeTextShares;
            }

            await pandacapDbContext.SaveChangesAsync(cancellationToken);

            return RedirectToAction(nameof(FollowingAndFeeds));
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Unfollow(string id, CancellationToken cancellationToken)
        {
            await foreach (var follow in pandacapDbContext.ActivityPubFollows
                .Where(f => f.ActorId == id)
                .AsAsyncEnumerable()
                .WithCancellation(cancellationToken))
            {
                pandacapDbContext.ActivityPubOutboundActivities.Add(new()
                {
                    Id = Guid.NewGuid(),
                    Inbox = follow.Inbox,
                    JsonBody = relationshipTranslator.BuildFollowUndo(
                        follow.FollowGuid,
                        follow.ActorId),
                    StoredAt = DateTimeOffset.UtcNow
                });

                pandacapDbContext.ActivityPubFollows.Remove(follow);
            }

            await pandacapDbContext.SaveChangesAsync(cancellationToken);

            return RedirectToAction(nameof(FollowingAndFeeds));
        }

        [Authorize]
        public async Task<IActionResult> UpdateATProtoFeed(
            string did,
            CancellationToken cancellationToken)
        {
            var feed = await pandacapDbContext.ATProtoFeeds
                .Where(f => f.DID == did)
                .FirstAsync(cancellationToken);

            IFollow follow = feed;

            return View(new ATProtoFeedModel
            {
                DID = feed.DID,
                Handle = feed.Handle,
                Avatar = follow.IconUrl,
                Public = feed.Public == true,
                IncludePostsWithoutImages = feed.IncludePostsWithoutImages,
                IncludeReplies = feed.IncludeReplies,
                IncludeQuotePosts = feed.IncludeQuotePosts,
                IgnoreImages = feed.IgnoreImages,
                IncludeBlueskyLikes = feed.NSIDs.Contains("app.bsky.feed.like"),
                IncludeBlueskyPosts = feed.NSIDs.Contains("app.bsky.feed.post"),
                IncludeBlueskyReposts = feed.NSIDs.Contains("app.bsky.feed.repost"),
                IncludeStandardSiteDocuments = feed.NSIDs.Contains("site.standard.document")
            });
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RefreshATProtoFeed(
            string did,
            CancellationToken cancellationToken)
        {
            var feed = await pandacapDbContext.ATProtoFeeds
                .Where(f => f.DID == did)
                .FirstOrDefaultAsync(cancellationToken);

            await atProtoFeedRefresher.RefreshFeedAsync(did, cancellationToken);
            return RedirectToAction(nameof(UpdateATProtoFeed), new { did });
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateATProtoFeed(ATProtoFeedModel model, CancellationToken cancellationToken)
        {
            await foreach (var follow in pandacapDbContext.ATProtoFeeds
                .Where(f => f.DID == model.DID)
                .AsAsyncEnumerable()
                .WithCancellation(cancellationToken))
            {
                follow.Public = model.Public;

                follow.IgnoreImages = model.IgnoreImages;
                follow.IncludePostsWithoutImages = model.IncludePostsWithoutImages;
                follow.IncludeReplies = model.IncludeReplies;
                follow.IncludeQuotePosts = model.IncludeQuotePosts;

                if (model.IncludeBlueskyLikes)
                    follow.NSIDs.Add("app.bsky.feed.like");
                else
                    follow.NSIDs.Remove("app.bsky.feed.like");

                if (model.IncludeBlueskyPosts)
                    follow.NSIDs.Add("app.bsky.feed.post");
                else
                    follow.NSIDs.Remove("app.bsky.feed.post");

                if (model.IncludeBlueskyReposts)
                    follow.NSIDs.Add("app.bsky.feed.repost");
                else
                    follow.NSIDs.Remove("app.bsky.feed.repost");

                if (model.IncludeStandardSiteDocuments)
                    follow.NSIDs.Add("site.standard.document");
                else
                    follow.NSIDs.Remove("site.standard.document");

                follow.LastCommitCID = null;
            }

            await pandacapDbContext.SaveChangesAsync(cancellationToken);

            return RedirectToAction(nameof(UpdateATProtoFeed), new { model.DID });
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveATProtoFeed(string did, CancellationToken cancellationToken)
        {
            await foreach (var feed in pandacapDbContext.ATProtoFeeds.Where(f => f.DID == did).AsAsyncEnumerable())
                pandacapDbContext.ATProtoFeeds.Remove(feed);

            await pandacapDbContext.SaveChangesAsync(cancellationToken);

            return RedirectToAction(nameof(FollowingAndFeeds));
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddFeed(string url, CancellationToken cancellationToken)
        {
            await feedRefresher.AddFeedAsync(url, cancellationToken);
            return RedirectToAction(nameof(FollowingAndFeeds));
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ShowFeed(Guid id, CancellationToken cancellationToken)
        {
            await foreach (var feed in pandacapDbContext.GeneralFeeds.Where(f => f.Id == id).AsAsyncEnumerable())
                feed.Public = true;

            await pandacapDbContext.SaveChangesAsync(cancellationToken);

            return RedirectToAction(nameof(FollowingAndFeeds));
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> HideFeed(Guid id, CancellationToken cancellationToken)
        {
            await foreach (var feed in pandacapDbContext.GeneralFeeds.Where(f => f.Id == id).AsAsyncEnumerable())
                feed.Public = false;

            await pandacapDbContext.SaveChangesAsync(cancellationToken);

            return RedirectToAction(nameof(FollowingAndFeeds));
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RefreshFeed(Guid id, CancellationToken cancellationToken)
        {
            await feedRefresher.RefreshFeedAsync(id, cancellationToken);
            return RedirectToAction(nameof(FollowingAndFeeds));
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveFeed(Guid id, CancellationToken cancellationToken)
        {
            await foreach (var feed in pandacapDbContext.GeneralFeeds.Where(f => f.Id == id).AsAsyncEnumerable())
                pandacapDbContext.GeneralFeeds.Remove(feed);

            await pandacapDbContext.SaveChangesAsync(cancellationToken);

            return RedirectToAction(nameof(FollowingAndFeeds));
        }

        public IActionResult Feeds()
        {
            return RedirectToAction(nameof(FollowingAndFeeds));
        }

        private async IAsyncEnumerable<IFollow> EnumerateFollowsAsync()
        {
            await foreach (var x in pandacapDbContext.ATProtoFeeds) yield return x;
            await foreach (var x in pandacapDbContext.ActivityPubFollows) yield return x;
            await foreach (var x in pandacapDbContext.GeneralFeeds) yield return x;
        }

        private IAsyncEnumerable<IFollow> EnumeratePublicFollowsAsync() =>
            EnumerateFollowsAsync()
            .Where(f => User.Identity?.IsAuthenticated == true || (f.Public && f.IsRecentlyActive()))
            .OrderBy(f => f.Username);

        public async Task<IActionResult> FollowingAndFeeds(CancellationToken cancellationToken)
        {
            var all = await EnumeratePublicFollowsAsync()
                .ToListAsync(cancellationToken);

            return View("FollowingAndFeeds", new FollowingAndFeedsViewModel
            {
                Items = all,
                ProblemInboxes = await GetProblemInboxesAsync(cancellationToken)
            });
        }

        [Authorize]
        public IActionResult UploadAvatar()
        {
            return View();
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadAvatar(
            IFormFile file,
            CancellationToken cancellationToken)
        {
            var oldAvatars = await pandacapDbContext.Avatars.ToListAsync(cancellationToken);

            var newAvatar = new Avatar
            {
                Id = Guid.NewGuid(),
                ContentType = file.ContentType
            };

            using var stream = file.OpenReadStream();

            await blobServiceClient
                .GetBlobContainerClient("blobs")
                .UploadBlobAsync(newAvatar.BlobName, stream, cancellationToken);

            pandacapDbContext.Avatars.RemoveRange(oldAvatars);
            pandacapDbContext.Avatars.Add(newAvatar);

            foreach (string inbox in await deliveryInboxCollector.GetDeliveryInboxesAsync(
                cancellationToken: cancellationToken))
            {
                pandacapDbContext.ActivityPubOutboundActivities.Add(new()
                {
                    Id = Guid.NewGuid(),
                    JsonBody = profileTranslator.BuildProfileUpdate(
                        await GetActivityPubProfileAsync(cancellationToken)),
                    Inbox = inbox,
                    StoredAt = DateTimeOffset.UtcNow
                });
            }

            await pandacapDbContext.SaveChangesAsync(cancellationToken);

            foreach (var avatar in oldAvatars)
            {
                await blobServiceClient
                    .GetBlobContainerClient("blobs")
                    .DeleteBlobIfExistsAsync(avatar.BlobName, cancellationToken: cancellationToken);
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PushActorUpdate(
            CancellationToken cancellationToken)
        {
            foreach (string inbox in await deliveryInboxCollector.GetDeliveryInboxesAsync(
                cancellationToken: cancellationToken))
            {
                pandacapDbContext.ActivityPubOutboundActivities.Add(new()
                {
                    Id = Guid.NewGuid(),
                    JsonBody = profileTranslator.BuildProfileUpdate(
                        await GetActivityPubProfileAsync(cancellationToken)),
                    Inbox = inbox,
                    StoredAt = DateTimeOffset.UtcNow
                });
            }

            await pandacapDbContext.SaveChangesAsync(cancellationToken);

            return RedirectToAction(nameof(Index));
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
