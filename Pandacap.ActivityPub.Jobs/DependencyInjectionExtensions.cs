using Microsoft.Extensions.DependencyInjection;
using Pandacap.ActivityPub.Jobs.Interfaces;

namespace Pandacap.ActivityPub.Jobs
{
    public static class DependencyInjectionExtensions
    {
        public static IServiceCollection AddActivityPubJobServices(this IServiceCollection serviceCollection) =>
            serviceCollection
            .AddScoped<IInboundActivityJobService, InboundActivityJobService>()
            .AddScoped<IOutboundActivityJobService, OutboundActivityJobService>()
            .AddScoped<IRelationshipStatusUpdateService, RelationshipStatusUpdateService>();
    }
}
