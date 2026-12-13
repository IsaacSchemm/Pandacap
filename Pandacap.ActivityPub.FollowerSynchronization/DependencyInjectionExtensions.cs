using Microsoft.Extensions.DependencyInjection;
using Pandacap.ActivityPub.FollowerSynchronization.Interfaces;

namespace Pandacap.ActivityPub.FollowerSynchronization
{
    public static class DependencyInjectionExtensions
    {
        public static IServiceCollection AddActivityPubFollowerSynchronizationServices(this IServiceCollection serviceCollection) =>
            serviceCollection
            .AddScoped<IActivityPubRelationshipListService, ActivityPubRelationshipListService>();
    }
}
