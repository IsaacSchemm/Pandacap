using Microsoft.EntityFrameworkCore;
using Pandacap.ActivityPub.Jobs.Interfaces;
using Pandacap.Configuration;
using Pandacap.Database;

namespace Pandacap.ActivityPub.Jobs
{
    public class OutboundActivityJobService(
        IHttpClientFactory httpClientFactory,
        PandacapDbContext pandacapDbContext) : IOutboundActivityJobService
    {
        public async Task SendAllAsync(
            DateTimeOffset olderThan,
            CancellationToken cancellationToken)
        {
            using var client = httpClientFactory.CreateClient();

            var now = DateTimeOffset.UtcNow;

            var query = pandacapDbContext.ActivityPubOutboundActivities
                .AsNoTracking()
                .Where(r => r.StoredAt < olderThan)
                .OrderBy(r => r.StoredAt)
                .Select(r => new
                {
                    r.Id,
                    r.DelayUntil
                })
                .AsAsyncEnumerable();

            await foreach (var activity in query.WithCancellation(cancellationToken))
            {
                try
                {
                    if (activity.DelayUntil > DateTimeOffset.UtcNow)
                        continue;

                    using var resp = await client.PostAsync(
                        $"https://{DeploymentInformation.ApplicationHostname}/ActivityPub/SendActivity",
                        new FormUrlEncodedContent(
                            new Dictionary<string, string>
                            {
                                ["id"] = $"{activity.Id}"
                            }),
                        cancellationToken);

                    resp.EnsureSuccessStatusCode();
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(ex);

                    await Task.Delay(
                        TimeSpan.FromMinutes(30),
                        cancellationToken);

                    break;
                }
            }
        }
    }
}
