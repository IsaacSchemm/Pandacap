using Microsoft.Azure.Functions.Worker;
using Pandacap.ActivityPub.Jobs.Interfaces;
using Pandacap.Bridging.Interfaces;
using Pandacap.Ingestion.Interfaces;

namespace Pandacap.Functions
{
    public class RedundancyJobDaily(
        IATProtoFeedRefresher atProtoFeedRefresher,
        IBridgedPostLinker bridgedPostLinker,
        IFeedRefresher feedRefresher,
        IInboundActivityJobService inboundActivityJobService,
        IOutboundActivityJobService outboundActivityJobService,
        IRelationshipStatusUpdateService relationshipStatusUpdateService)
    {
        [Function("RedundancyJobDaily")]
        public async Task Run([TimerTrigger("40 45 12 * * *")] TimerInfo _)
        {
            try
            {
                await atProtoFeedRefresher.RefreshAllAsync();
            }
            catch (Exception) { }

            try
            {
                await feedRefresher.RefreshAllAsync();
            }
            catch (Exception) { }

            await outboundActivityJobService.SendAllAsync(
                olderThan: DateTimeOffset.UtcNow.AddHours(-1),
                CancellationToken.None);

            await inboundActivityJobService.ProcessAllAsync(
                olderThan: DateTimeOffset.UtcNow.AddHours(-1),
                CancellationToken.None);

            await inboundActivityJobService.ProcessAllAsync(
                olderThan: DateTimeOffset.UtcNow.AddHours(-1),
                CancellationToken.None);

            await relationshipStatusUpdateService.UpdateAllAsync(
                CancellationToken.None);

            await bridgedPostLinker.LinkAllBridgedPostsAsync();
        }
    }
}
