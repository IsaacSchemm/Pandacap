using Microsoft.Extensions.DependencyInjection;
using Pandacap.ATProto.FollowerEnumeration.Interfaces;

namespace Pandacap.ATProto.FollowerEnumeration
{
    public static class DependencyInjectionExtensions
    {
        public static IServiceCollection AddBlueskyFollowerService(this IServiceCollection serviceCollection) =>
            serviceCollection
            .AddScoped<IBlueskyFollowerService, BlueskyFollowerService>();
    }
}
