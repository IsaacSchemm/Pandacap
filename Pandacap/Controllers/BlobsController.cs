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
            if (DateTimeOffset.UtcNow < new DateTime(2026, 12, 25)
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

        [Route("Blobs/UserPosts/{postId}/{blobId}")]
        [ResponseCache(Duration = 604800, Location = ResponseCacheLocation.Any)]
        public async Task<IActionResult> Images(Guid postId, Guid blobId, CancellationToken cancellationToken)
        {
            // Blobs for older posts are delivered by an alternate server, which is in a different
            // Azure region and has a separate quota. This prevents an exceeded quota on that server
            // from impacting other features of the application.

            // For those posts, if the user agent string is not a recognized web browser,
            // requests are blocked outside of a 30-minute period each day before the quota resets,
            // which should limit how often the alternate server goes down.

            var post = await pandacapDbContext.Posts.Where(p => p.Id == postId)
                .SingleOrDefaultAsync(cancellationToken);

            if (post == null)
                return NotFound();

            var age = DateTimeOffset.UtcNow - post.PublishedTime;

            if (age > TimeSpan.FromDays(30))
            {
                var targetDate = DateTime.UtcNow.Date.AddDays(1);

                var targetTime = new DateTimeOffset(targetDate, TimeSpan.Zero) - TimeSpan.FromMinutes(30);

                var userAgent = userAgentStringParser.Parse(Request.Headers.UserAgent);

                if (!userAgent.IsBrowser && DateTimeOffset.UtcNow < targetTime)
                {
                    Response.Headers.RetryAfter = $"{targetTime:R}";
                    return StatusCode(503);
                }

                if (Request.Host.Host != DeploymentInformation.ImageHostname)
                    return Redirect($"https://{DeploymentInformation.ImageHostname}/Blobs/UserPosts/{postId}/{blobId}");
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
