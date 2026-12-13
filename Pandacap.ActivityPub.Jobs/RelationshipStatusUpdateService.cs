using Microsoft.EntityFrameworkCore;
using Microsoft.FSharp.Collections;
using Pandacap.ActivityPub.Jobs.Interfaces;
using Pandacap.Configuration;
using Pandacap.Database;
using Pandacap.UI.Elements;

namespace Pandacap.ActivityPub.Jobs
{
    internal class RelationshipStatusUpdateService(
        IHttpClientFactory httpClientFactory,
        PandacapDbContext pandacapDbContext) : IRelationshipStatusUpdateService
    {
        public async Task UpdateAllAsync(CancellationToken cancellationToken)
        {
            using var client = httpClientFactory.CreateClient();

            var now = DateTimeOffset.UtcNow;

            var query1 = await pandacapDbContext.ActivityPubFollowers
                .AsNoTracking()
                .Select(r => new
                {
                    r.ActorId,
                    r.RemoteRelationshipStatus
                })
                .AsAsyncEnumerable()
                .Where(r => r.RemoteRelationshipStatus.IsPending())
                .Select(r => r.ActorId)
                .ToListAsync(cancellationToken);

            var query2 = await pandacapDbContext.ActivityPubFollows
                .AsNoTracking()
                .Select(r => new
                {
                    r.ActorId,
                    r.RemoteRelationshipStatus
                })
                .AsAsyncEnumerable()
                .Where(r => r.RemoteRelationshipStatus.IsPending())
                .Select(r => r.ActorId)
                .ToListAsync(cancellationToken);

            FSharpSet<string> actorIds = [.. query1, .. query2];

            foreach (var actorId in actorIds)
            {
                using var resp = await client.PostAsync(
                    $"https://{DeploymentInformation.ActivityPubHostname}/ActivityPub/UpdateRelationshipStatus",
                    new FormUrlEncodedContent(
                        new Dictionary<string, string>
                        {
                            ["actorId"] = actorId
                        }),
                    cancellationToken);

                resp.EnsureSuccessStatusCode();
            }
        }
    }
}
