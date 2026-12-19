using Azure.Storage.Blobs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.FSharp.Collections;
using Pandacap.Configuration;
using Pandacap.Database;

namespace Pandacap.Controllers
{
    public class BlobsController(
        BlobServiceClient blobServiceClient,
        PandacapDbContext pandacapDbContext) : Controller
    {
        private async Task LogAsync(object blobName, CancellationToken cancellationToken)
        {
            if (DateTimeOffset.UtcNow < new DateTime(2026, 12, 21)
                && await pandacapDbContext.BlobAccessLogEntries.CountAsync(cancellationToken) < 1000)
            {
                pandacapDbContext.BlobAccessLogEntries.Add(new()
                {
                    BlobAccessLogEntryId = Guid.NewGuid(),
                    BlobName = $"{blobName}",
                    Timestamp = DateTimeOffset.UtcNow,
                    UserAgent = (Request?.Headers?.UserAgent)?.ToString(),
                    IpAddress = Request?.HttpContext?.Connection?.RemoteIpAddress?.ToString(),
                });

                await pandacapDbContext.SaveChangesAsync(cancellationToken);
            }

            if (DateTimeOffset.UtcNow.Year >= 2027)
            {
                var found = false;

                await foreach (var entry in pandacapDbContext.BlobAccessLogEntries)
                {
                    found = true;
                    pandacapDbContext.BlobAccessLogEntries.Remove(entry);
                }

                if (found)
                    await pandacapDbContext.SaveChangesAsync(cancellationToken);
            }
        }

        private async Task<IActionResult> ProxyAsync(Post post, Guid blobId, CancellationToken cancellationToken)
        {
            foreach (var br in post.Blobs)
            {
                if (br.Id == blobId)
                {
                    var blob = await blobServiceClient
                        .GetBlobContainerClient("blobs")
                        .GetBlobClient($"{br.Id}")
                        .DownloadStreamingAsync(cancellationToken: cancellationToken);

                    return File(
                        blob.Value.Content,
                        br.ContentType);
                }
            }

            return NotFound();
        }

        private static readonly FSharpSet<string> AllowedUserAgentSubstrings = [
            "bluesky-firehose-labeler",
            "Wafrn",
            "Bridgy Fed",
            "BskyAppView",
            "BskyAppView",
        ];

        private static readonly FSharpSet<string> KnownBotUserAgentSubstrings = [
            "ShapBot", // https://parallel.ai/parallel-web-systems-bots
            "KeenableBot", // https://app.keenable.ai/bot
            "ClaudeBot",
        ];

        private static bool IsKnownBot(string? str) =>
            str != null && KnownBotUserAgentSubstrings.Any(str.Contains);

        [Route("Blobs/UserPosts/{postId}/{blobId}")]
        [ResponseCache(Duration = 604800, Location = ResponseCacheLocation.Any)]
        public async Task<IActionResult> Images(Guid postId, Guid blobId, CancellationToken cancellationToken)
        {
            // Guard against accidental DoS on low Azure tiers:
            // 1. Blobs attached to old posts are delivered by an alternate server in a different Azure region
            // 2. A handful of known bots are blocked from downloading post blobs except in a short period before the quota resets

            var targetTime = DateTimeOffset.UtcNow.Date.AddDays(1) - TimeSpan.FromMinutes(30);

            if (Request.Headers.UserAgent.Any(IsKnownBot)
                && DateTimeOffset.UtcNow < targetTime)
            {
                Request.Headers.RetryAfter = $"{targetTime:R}";
                return StatusCode(503);
            }

            var post = await pandacapDbContext.Posts.Where(p => p.Id == postId)
                .SingleOrDefaultAsync(cancellationToken);

            if (post == null)
                return NotFound();

            var age = DateTimeOffset.UtcNow - post.PublishedTime;
            if (age > TimeSpan.FromDays(1) && Request.Host.Host != DeploymentInformation.ImageHostname)
                return Redirect($"https://{DeploymentInformation.ImageHostname}/Blobs/UserPosts/{postId}/{blobId}");

            var image = post.Blobs.FirstOrDefault(b => b.Id == blobId);

            if (image == null)
                return NotFound();

            await LogAsync(blobId, cancellationToken);

            return await ProxyAsync(post, image.Id, cancellationToken);
        }

        [Route("Blobs/Uploads/{id}")]
        [ResponseCache(Duration = 604800, Location = ResponseCacheLocation.Any)]
        public async Task<IActionResult> Uploads(Guid id, CancellationToken cancellationToken)
        {
            var upload = await pandacapDbContext.Uploads
                .Where(p => p.Id == id)
                .SingleOrDefaultAsync(cancellationToken);

            if (upload == null)
                return NotFound();

            await LogAsync(upload.Id, cancellationToken);

            var blob = await blobServiceClient
                .GetBlobContainerClient("blobs")
                .GetBlobClient($"{upload.Id}")
                .DownloadStreamingAsync(cancellationToken: cancellationToken);

            return File(
                blob.Value.Content,
                upload.ContentType);
        }

        [Route("Blobs/Uploads/{id}/Raster")]
        [ResponseCache(Duration = 604800, Location = ResponseCacheLocation.Any)]
        public async Task<IActionResult> UploadsRaster(Guid id, CancellationToken cancellationToken)
        {
            var upload = await pandacapDbContext.Uploads
                .Where(p => p.Id == id)
                .SingleOrDefaultAsync(cancellationToken);

            if (upload == null)
                return NotFound();

            return RedirectToAction(nameof(Uploads), new { id = upload.Raster ?? id });
        }

        [Route("Blobs/Avatar")]
        [Route("Blobs/Avatar/{id}")]
        [ResponseCache(Duration = 604800, Location = ResponseCacheLocation.Any)]
        public async Task<IActionResult> Avatar(Guid? id, CancellationToken cancellationToken)
        {
            var avatars = await pandacapDbContext.Avatars
                .ToListAsync(cancellationToken);

            var avatar = avatars.FirstOrDefault(a => a.Id == id)
                ?? avatars.FirstOrDefault();

            if (avatar == null)
                return Redirect("/images/trgray.svg");

            await LogAsync(avatar.BlobName, cancellationToken);

            var blob = await blobServiceClient
                .GetBlobContainerClient("blobs")
                .GetBlobClient(avatar.BlobName)
                .DownloadStreamingAsync(cancellationToken: cancellationToken);

            return File(
                blob.Value.Content,
                avatar.ContentType);
        }
    }
}
