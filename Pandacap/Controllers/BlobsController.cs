using Azure.Storage.Blobs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Pandacap.Configuration;
using Pandacap.Database;
using Pandacap.UserAgentStrings.Interfaces;

namespace Pandacap.Controllers
{
    public class BlobsController(
        BlobServiceClient blobServiceClient,
        PandacapDbContext pandacapDbContext,
        IUserAgentStringParser userAgentStringParser) : Controller
    {
        private async Task LogAsync(object blobName, CancellationToken cancellationToken)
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

        [Route("Blobs/UserPosts/{postId}/{blobId}")]
        [ResponseCache(Duration = 604800, Location = ResponseCacheLocation.Any)]
        public async Task<IActionResult> Images(Guid postId, Guid blobId, CancellationToken cancellationToken)
        {
            // For new posts (those within the past week) and for known web browsers, blobs are delivered from the main Pandacap server.
            // Other posts are delivered from an alternate server with a separate different data output quota.
            // This prevents an exceeded quota on that server from impacting the rest of the application.

            var post = await pandacapDbContext.Posts.Where(p => p.Id == postId)
                .SingleOrDefaultAsync(cancellationToken);

            if (post == null)
                return NotFound();

            var age = DateTimeOffset.UtcNow - post.PublishedTime;

            if (age > TimeSpan.FromDays(7))
            {
                var targetDate = DateTime.UtcNow.Date.AddDays(1);

                var targetTime = new DateTimeOffset(targetDate, TimeSpan.Zero) - TimeSpan.FromMinutes(30);

                var userAgent = userAgentStringParser.Parse(Request.Headers.UserAgent);

                if (!userAgent.IsBrowser && DateTimeOffset.UtcNow < targetTime)
                {
                    Response.Headers.RetryAfter = $"{targetTime:R}";
                    return StatusCode(503);
                }
            }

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
