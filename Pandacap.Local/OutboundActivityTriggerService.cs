using Pandacap.ActivityPub.Jobs.Interfaces;

namespace Pandacap.Local
{
    public class OutboundActivityTriggerService(IServiceScopeFactory serviceScopeFactory) : IPandacapBackgroundService
    {
        public async Task RunAsync(CancellationToken cancellationToken)
        {
            using var scope = serviceScopeFactory.CreateScope();

            var service = scope.ServiceProvider
                .GetRequiredService<IInboundActivityJobService>();

            await service.ProcessAllAsync(
                olderThan: DateTimeOffset.UtcNow,
                cancellationToken);
        }
    }
}
