using Pandacap.PeriodicTasks.Interfaces;

namespace Pandacap.Local
{
    public class InboundActivityCleanupService(IServiceScopeFactory serviceScopeFactory) : IPandacapBackgroundService
    {
        public async Task RunAsync(CancellationToken cancellationToken)
        {
            using var scope = serviceScopeFactory.CreateScope();

            await scope.ServiceProvider
                .GetRequiredService<ICleanupService>()
                .RemoveOldInboundActivitiesAsync(cancellationToken);
        }
    }
}
