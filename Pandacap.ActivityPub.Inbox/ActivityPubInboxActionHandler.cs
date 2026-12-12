using Microsoft.EntityFrameworkCore;
using Pandacap.ActivityPub.Inbox.Interfaces;
using Pandacap.ActivityPub.Models;
using Pandacap.ActivityPub.RemoteObjects.Interfaces;
using Pandacap.ActivityPub.RemoteObjects.Models;
using Pandacap.ActivityPub.Replies.Interfaces;
using Pandacap.ActivityPub.Services.Interfaces;
using Pandacap.Database;
using Pandacap.UI.Elements;
using System.Runtime.CompilerServices;

namespace Pandacap.ActivityPub.Inbox
{
    internal class ActivityPubInboxActionHandler(
        IActivityPubRelationshipTranslator activityPubRelationshipTranslator,
        IActivityPubRemotePostService activityPubRemotePostService,
        IActivityPubRequestHandler activityPubRequestHandler,
        IReplyCollationService replyCollationService,
        PandacapDbContext pandacapDbContext) : IActivityPubInboxActionHandler
    {
        private async IAsyncEnumerable<InboxActivityStreamsPost.Image> CollectAttachmentsAsync(
            RemotePost remotePost,
            RemoteActor sendingActor,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            // Collect all attachments on a remote ActivityPub post,
            // so they can be attached as images to the copy of the post in Pandacap's inbox.

            // Pandacap will not store images from a remote post unless it is following the actor
            // _and_ has the "ignore images" flag turned off for that actor.

            int count = await pandacapDbContext.ActivityPubFollows
                .Where(f => f.ActorId == sendingActor.Id && f.IgnoreImages == false)
                .CountAsync(cancellationToken);

            if (count > 0)
            {
                foreach (var attachment in remotePost.Attachments)
                {
                    yield return new()
                    {
                        Name = attachment.Name,
                        Url = attachment.Url
                    };
                }
            }
        }

        public async Task<bool> IsActorKnownAsync(string actorId, CancellationToken cancellationToken)
        {
            return await pandacapDbContext.ActivityPubFollowers.CountAsync(f => f.ActorId == actorId, cancellationToken) > 0
                || await pandacapDbContext.ActivityPubFollows.CountAsync(f => f.ActorId == actorId, cancellationToken) > 0;
        }

        public async Task UpdateRemoteActorAsync(RemoteActor actor, CancellationToken cancellationToken)
        {
            // Update the Follower and Follow records (if any) for this actor.

            // Follow records are visible to the public (they're all listed in
            // the ActivityPub following collection, even if they're hidden in
            // the web UI), so the actor's name, URL, and icon should be kept
            // up to date.

            // Inbox URLs are used to send new posts to followers and to send
            // deletion notifications to all known servers.

            await foreach (var follower in pandacapDbContext.ActivityPubFollowers
                .Where(f => f.ActorId == actor.Id)
                .AsAsyncEnumerable())
            {
                follower.Inbox = actor.Inbox;
                follower.SharedInbox = actor.SharedInbox;
                follower.PreferredUsername = actor.PreferredUsername;
                follower.Url = actor.Url;
                follower.IconUrl = actor.IconUrl;
            }

            await foreach (var follow in pandacapDbContext.ActivityPubFollows
                .Where(f => f.ActorId == actor.Id)
                .AsAsyncEnumerable())
            {
                follow.Inbox = actor.Inbox;
                follow.SharedInbox = actor.SharedInbox;
                follow.PreferredUsername = actor.PreferredUsername;
                follow.Url = actor.Url;
                follow.IconUrl = actor.IconUrl;
            }

            await pandacapDbContext.SaveChangesAsync(cancellationToken);
        }

        public async Task MarkFollowerAsync(string followId, string actorId, bool accepted, CancellationToken cancellationToken)
        {
            // Indicate that this follow request was either accepted or not accepted.

            var follows = await pandacapDbContext.ActivityPubFollows
                .Where(f => f.ActorId == actorId)
                .ToListAsync(cancellationToken);

            foreach (var follow in follows)
            {
                if (followId.Contains($"{follow.FollowGuid}"))
                {
                    follow.ApprovalStatus = accepted
                        ? RemoteActorRelationship.RelationshipApprovalStatus.Approved
                        : RemoteActorRelationship.RelationshipApprovalStatus.Unapproved;

                    follow.ApprovalCertainty = RemoteActorRelationship.RelationshipApprovalCertainty.Probable;
                }
            }

            await pandacapDbContext.SaveChangesAsync(cancellationToken);
        }

        public async Task RecordFollowAsync(string followActivityId, RemoteActor actor, CancellationToken cancellationToken)
        {
            // Record this ActivityPub actor as one of our followers, so we can send them new posts.

            var existing = await pandacapDbContext.ActivityPubFollowers
                .Where(f => f.ActorId == actor.Id)
                .SingleOrDefaultAsync(cancellationToken);

            if (existing == null)
            {
                pandacapDbContext.ActivityPubFollowers.Add(new ActivityPubFollower
                {
                    ActorId = actor.Id,
                    AddedAt = DateTimeOffset.UtcNow,
                    ApprovalStatus = RemoteActorRelationship.RelationshipApprovalStatus.Approved,
                    ApprovalCertainty = RemoteActorRelationship.RelationshipApprovalCertainty.Probable,
                    Inbox = actor.Inbox,
                    SharedInbox = actor.SharedInbox,
                    PreferredUsername = actor.PreferredUsername,
                    Url = actor.Url,
                    IconUrl = actor.IconUrl
                });
            }

            // Queue an Accept notification to be sent to this actor.
            // (Pandacap automatically approves all ActivityPub followers.)

            // This Accept activity must contain the entire Follow activity, not just its ID
            // (needed for Pixelfed compatibility, late 2026).

            // Send the activity immediately so the remote actor can process it
            // before Pandacap's next actor relationship refresh.

            await activityPubRequestHandler.PostAsync(
                new Uri(actor.Inbox),
                activityPubRelationshipTranslator.BuildFollowAccept(
                    followActivityId,
                    actor.Id),
                cancellationToken);

            await pandacapDbContext.SaveChangesAsync(cancellationToken);
        }

        public async Task EraseFollowAsync(string actorId, CancellationToken cancellationToken)
        {
            // Remove this ActivityPub actor from the list of users who follow us.

            await foreach (var follower in pandacapDbContext.ActivityPubFollowers
                .Where(f => f.ActorId == actorId)
                .AsAsyncEnumerable()
                .WithCancellation(cancellationToken))
            {
                pandacapDbContext.Remove(follower);
            }

            await pandacapDbContext.SaveChangesAsync(cancellationToken);
        }

        public async Task RecordInteractionAsync(string activityId, string interactedWithId, string actorId, string activityType, CancellationToken cancellationToken)
        {
            // Record an interaction with a post in a minimal way, so that it appears in the Notifications section.

            pandacapDbContext.PostActivities.Add(new()
            {
                Id = activityId,
                InReplyTo = interactedWithId,
                ActorId = actorId,
                ActivityType = activityType.Replace("https://www.w3.org/ns/activitystreams#", ""),
                AddedAt = DateTimeOffset.UtcNow
            });

            await pandacapDbContext.SaveChangesAsync(cancellationToken);
        }

        public async Task EraseInteractionAsync(string activityId, string actorId, CancellationToken cancellationToken)
        {
            // Remove the minimal post interaction record (i.e. if the interaction, e.g. a repost, was deleted / revoked).

            var postActivities = await pandacapDbContext.PostActivities
                .Where(a => a.Id == activityId)
                .Where(a => a.ActorId == actorId)
                .ToListAsync(cancellationToken);

            pandacapDbContext.RemoveRange(postActivities);
            await pandacapDbContext.SaveChangesAsync(cancellationToken);
        }

        public async Task RecordAnnouncementAsync(RemoteActor announcingActor, string announceActivityId, string objectId, CancellationToken cancellationToken)
        {
            // Check whether the actor doing the repost is one which Pandacap follows.

            var follow = await pandacapDbContext.ActivityPubFollows
                 .Where(f => f.ActorId == announcingActor.Id)
                 .FirstOrDefaultAsync(cancellationToken);

            if (follow == null)
                return;

            // Download the remote ActivityPub post from its original server.

            var remotePost = await activityPubRemotePostService.FetchPostAsync(objectId, CancellationToken.None);

            // Determine whether we should include this post in the inbox.

            bool include = remotePost.Attachments.Length > 0
                ? follow.IncludeImageShares == true
                : follow.IncludeTextShares == true;

            // If the actor doing the repost is a Group (e.g. a Lemmy community), always include it.

            // Note that following a community from Pandacap is not the intended way of interacting with Lemmy.
            // Lemmy communities can be bookmarked and viewed in the Communities section of Pandacap.

            var groups = remotePost.To
                .OfType<RemoteAddressee.Actor>()
                .Where(actor => actor.Type == "https://www.w3.org/ns/activitystreams#Group")
                .Select(actor => actor.Id);

            if (groups.Contains(announcingActor.Id))
                include = true;

            if (!include)
                return;

            // Add the post to the inbox.

            // Pandacap determines whether to put the post in the Shares section based on whether
            // its original author is the same as the user reposting it, so self-reposts can end
            // up in the other sections.

            var originalActor = remotePost.AttributedTo;

            pandacapDbContext.InboxActivityStreamsPosts.Add(new InboxActivityStreamsPost
            {
                Id = Guid.NewGuid(),
                AnnounceId = announceActivityId,
                ObjectId = objectId,
                Author = new()
                {
                    Id = originalActor.Id,
                    Username = originalActor.PreferredUsername,
                    Usericon = originalActor.IconUrl
                },
                PostedBy = new()
                {
                    Id = announcingActor.Id,
                    Username = announcingActor.PreferredUsername,
                    Usericon = announcingActor.IconUrl
                },
                PostedAt = DateTimeOffset.UtcNow,
                Summary = remotePost.Summary,
                Sensitive = remotePost.Sensitive,
                Name = remotePost.Name,
                Content = remotePost.SanitizedContent,
                Attachments = await CollectAttachmentsAsync(remotePost, announcingActor, cancellationToken).ToListAsync(cancellationToken)
            });

            await pandacapDbContext.SaveChangesAsync(cancellationToken);
        }

        public async Task EraseAnnouncementAsync(string announceId, string actorId, CancellationToken cancellationToken)
        {
            // Remove any Pandacap inbox entry (dismissed or not) of a particular actor reposting a particular post.

            var announcements = await pandacapDbContext.InboxActivityStreamsPosts
                .Where(a => a.AnnounceId == announceId)
                .Where(a => a.PostedBy.Id == actorId)
                .ToListAsync(cancellationToken);

            pandacapDbContext.RemoveRange(announcements);
            await pandacapDbContext.SaveChangesAsync(cancellationToken);
        }

        public async Task RecordPostAsync(RemoteActor sendingActor, RemotePost remotePost, CancellationToken cancellationToken)
        {
            // Make sure that the ActivityPub user sending the activity is also the listed author of the post.

            if (remotePost.AttributedTo.Id != sendingActor.Id)
                return;

            // Update the follow record (if any) to record that this user is active, which will make them appear in the Following UI.

            var follow = await pandacapDbContext.ActivityPubFollows
                .Where(f => f.ActorId == remotePost.AttributedTo.Id)
                .FirstOrDefaultAsync(cancellationToken);

            follow?.UpdateLastActive(remotePost.PostedAt);

            // Check whether this post is a mention addressed to Pandacap and/or a reply to another known post (local or remote).

            string? inReplyTo = await remotePost.InReplyTo
                .ToAsyncEnumerable()
                .Where(async (id, token) => await replyCollationService.IsOriginalPostStoredAsync(id, token))
                .FirstOrDefaultAsync(cancellationToken);

            bool isMention = remotePost.Recipients
                .Any(addressee => addressee.Id == ActivityPubHostInformation.ActorId);

            if (inReplyTo != null)
            {
                // This is a reply to a known post, so it should be shown in Notifications
                // and (at least in some cases) under the original post.

                pandacapDbContext.RemoteActivityPubReplies.Add(new()
                {
                    Id = Guid.NewGuid(),
                    ObjectId = remotePost.Id,
                    InReplyTo = inReplyTo,
                    CreatedBy = remotePost.AttributedTo.Id,
                    Username = remotePost.AttributedTo.PreferredUsername,
                    Usericon = remotePost.AttributedTo.IconUrl,
                    CreatedAt = remotePost.PostedAt,
                    Summary = remotePost.Summary,
                    Sensitive = remotePost.Sensitive,
                    Name = remotePost.Name,
                    HtmlContent = remotePost.SanitizedContent
                });

                await pandacapDbContext.SaveChangesAsync(cancellationToken);
            }
            else if (isMention)
            {
                // This is not a reply, but it is addressed to the Pandacap user (likely an @-mention).

                // Store it as a "remote addressed post" so it can be shown to the Pandacap user and
                // appears in Notifications.

                pandacapDbContext.RemoteActivityPubAddressedPosts.Add(new()
                {
                    Id = Guid.NewGuid(),
                    ObjectId = remotePost.Id,
                    CreatedBy = remotePost.AttributedTo.Id,
                    Username = remotePost.AttributedTo.PreferredUsername,
                    Usericon = remotePost.AttributedTo.IconUrl,
                    CreatedAt = remotePost.PostedAt,
                    Summary = remotePost.Summary,
                    Sensitive = remotePost.Sensitive,
                    Name = remotePost.Name,
                    HtmlContent = remotePost.SanitizedContent
                });

                await pandacapDbContext.SaveChangesAsync(cancellationToken);
            }
            else if (follow != null
                && ActivityPubInboxAddressingFilter.IsIncludedInInbox(remotePost, follow))
            {
                // This is a public post from a user we follow that does not address specific actors other than the Pandacap user.
                // Add it to the inbox.

                follow.PreferredUsername = remotePost.AttributedTo.PreferredUsername;
                follow.Url = remotePost.AttributedTo.Url;
                follow.IconUrl = remotePost.AttributedTo.IconUrl;

                string id = remotePost.Id;

                // Do not add the post to the inbox if it's already there.

                int existing = await pandacapDbContext.InboxActivityStreamsPosts
                    .Where(p => p.ObjectId == id)
                    .Where(p => p.PostedBy.Id == sendingActor.Id)
                    .CountAsync(cancellationToken);
                if (existing > 0)
                    return;

                pandacapDbContext.InboxActivityStreamsPosts.Add(new InboxActivityStreamsPost
                {
                    Id = Guid.NewGuid(),
                    ObjectId = id,
                    Author = new InboxActivityStreamsPost.User
                    {
                        Id = sendingActor.Id,
                        Username = sendingActor.PreferredUsername,
                        Usericon = sendingActor.IconUrl
                    },
                    PostedBy = new InboxActivityStreamsPost.User
                    {
                        Id = sendingActor.Id,
                        Username = sendingActor.PreferredUsername,
                        Usericon = sendingActor.IconUrl
                    },
                    PostedAt = remotePost.PostedAt,
                    Summary = remotePost.Summary,
                    Sensitive = remotePost.Sensitive,
                    Name = remotePost.Name,
                    Content = remotePost.SanitizedContent,
                    Attachments = await CollectAttachmentsAsync(remotePost, sendingActor, cancellationToken).ToListAsync(cancellationToken)
                });

                await pandacapDbContext.SaveChangesAsync(cancellationToken);
            }
        }

        public async Task<bool> IsPostKnownAsync(string postId, CancellationToken cancellationToken) =>
            await pandacapDbContext.RemoteActivityPubReplies
                .Where(reply => reply.ObjectId == postId)
                .AnyAsync(cancellationToken)
            || await pandacapDbContext.RemoteActivityPubAddressedPosts
                .Where(post => post.ObjectId == postId)
                .AnyAsync(cancellationToken)
            || await pandacapDbContext.InboxActivityStreamsPosts
                .Where(post => post.ObjectId == postId)
                .AnyAsync(cancellationToken)
            || await pandacapDbContext.ActivityPubFavorites
                .Where(post => post.ObjectId == postId)
                .AnyAsync(cancellationToken);

        public async Task UpdatePostAsync(RemoteActor actor, RemotePost remotePost, CancellationToken cancellationToken)
        {
            // For simplicity, ActivityPub posts in the Inbox keep their original form,
            // although when the Pandacap user clicks on them, the post will be re-fetched from the server for display.

            // Posts in Favorites keep the form they had when they were added to Favorites,
            // in keeping with Pandacap's general prohibition on publicly exposing other users'
            // content without an admin taking action, as they did when adding it to Favorites
            // in the first place. (An exception is made for a user's name and profile image.)

            // Mentions and replies, however, are updated when an update is received.

            if (remotePost.AttributedTo.Id != actor.Id)
                return;

            await foreach (var reply in pandacapDbContext.RemoteActivityPubReplies
                .Where(reply => reply.ObjectId == remotePost.Id)
                .AsAsyncEnumerable())
            {
                if (reply.CreatedBy != actor.Id)
                    continue;

                reply.CreatedBy = remotePost.AttributedTo.Id;
                reply.Username = remotePost.AttributedTo.PreferredUsername;
                reply.Usericon = remotePost.AttributedTo.IconUrl;
                reply.CreatedAt = remotePost.PostedAt;
                reply.Summary = remotePost.Summary;
                reply.Sensitive = remotePost.Sensitive;
                reply.Name = remotePost.Name;
                reply.HtmlContent = remotePost.SanitizedContent;
            }

            await foreach (var post in pandacapDbContext.RemoteActivityPubAddressedPosts
                .Where(post => post.ObjectId == remotePost.Id)
                .AsAsyncEnumerable())
            {
                if (post.CreatedBy != actor.Id)
                    continue;

                post.CreatedBy = remotePost.AttributedTo.Id;
                post.Username = remotePost.AttributedTo.PreferredUsername;
                post.Usericon = remotePost.AttributedTo.IconUrl;
                post.CreatedAt = remotePost.PostedAt;
                post.Summary = remotePost.Summary;
                post.Sensitive = remotePost.Sensitive;
                post.Name = remotePost.Name;
                post.HtmlContent = remotePost.SanitizedContent;
            }

            await pandacapDbContext.SaveChangesAsync(cancellationToken);
        }

        public async Task ErasePostAsync(string actorId, string deletedObjectId, CancellationToken cancellationToken)
        {
            // Remove all known copies of a remote ActivityPub post - mentions, replies, favorites, and inbox items.

            var inboxPosts = await pandacapDbContext.InboxActivityStreamsPosts
                .Where(post => post.ObjectId == deletedObjectId)
                .Where(post => post.Author.Id == actorId)
                .ToListAsync(cancellationToken);

            pandacapDbContext.RemoveRange(inboxPosts);

            var favorites = await pandacapDbContext.ActivityPubFavorites
                .Where(post => post.ObjectId == deletedObjectId)
                .Where(post => post.CreatedBy == actorId)
                .ToListAsync(cancellationToken);

            pandacapDbContext.RemoveRange(favorites);

            var replies = await pandacapDbContext.RemoteActivityPubReplies
                .Where(reply => reply.ObjectId == deletedObjectId)
                .Where(reply => reply.CreatedBy == actorId)
                .ToListAsync(cancellationToken);

            pandacapDbContext.RemoveRange(replies);

            var addressedPosts = await pandacapDbContext.RemoteActivityPubAddressedPosts
                .Where(post => post.ObjectId == deletedObjectId)
                .Where(post => post.CreatedBy == actorId)
                .ToListAsync(cancellationToken);

            pandacapDbContext.RemoveRange(addressedPosts);

            await pandacapDbContext.SaveChangesAsync(cancellationToken);
        }
    }
}
