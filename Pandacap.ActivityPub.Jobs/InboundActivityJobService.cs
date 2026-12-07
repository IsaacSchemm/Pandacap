using Microsoft.EntityFrameworkCore;
using Pandacap.ActivityPub.Jobs.Interfaces;
using Pandacap.Configuration;
using Pandacap.Database;

namespace Pandacap.ActivityPub.Jobs
{
    public class InboundActivityJobService(
        IHttpClientFactory httpClientFactory,
        PandacapDbContext pandacapDbContext) : IInboundActivityJobService
    {
        public async Task ProcessAllAsync(
            DateTimeOffset olderThan,
            CancellationToken cancellationToken)
        {
            using var client = httpClientFactory.CreateClient();

            var now = DateTimeOffset.UtcNow;

            var query = pandacapDbContext.ActivityPubInboundActivities
                .AsNoTracking()
                .Where(r => r.ReceivedAt < olderThan)
                .Where(r => r.ProcessedAt == null)
                .OrderBy(r => r.ReceivedAt)
                .Select(r => new
                {
                    r.Id
                })
                .AsAsyncEnumerable();

            await foreach (var activity in query.WithCancellation(cancellationToken))
            {
                try
                {
                    using var resp = await client.PostAsync(
                        $"https://{DeploymentInformation.ApplicationHostname}/ActivityPub/ProcessActivity",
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
