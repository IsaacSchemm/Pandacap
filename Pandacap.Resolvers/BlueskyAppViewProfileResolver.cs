using Pandacap.ATProto.HandleResolution.Interfaces;
using Pandacap.ATProto.Models;
using Pandacap.Resolvers.Models;
using System.Text.RegularExpressions;

namespace Pandacap.Resolvers
{
    internal partial class BlueskyAppViewProfileResolver(
        IATProtoHandleLookupClient atProtoHandleLookupClient
    ) : IResolver
    {
        public async Task<ResolverResult> ResolveAsync(
            string url,
            CancellationToken cancellationToken)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
                return ResolverResult.None;

            IEnumerable<string> hosts = BlueskyAppViews.Hosts;
            if (!hosts.Contains(uri.Host))
                return ResolverResult.None;

            var profileMatch = GetAppViewProfilePattern().Match(uri.AbsolutePath);
            if (!profileMatch.Success)
                return ResolverResult.None;

            var handle = profileMatch.Groups[1].Value;

            var did = await atProtoHandleLookupClient.FindDIDAsync(
                handle,
                cancellationToken);

            return ResolverResult.NewBlueskyProfile(did);
        }

        [GeneratedRegex(@"^/profile/([^/]+)$")]
        private static partial Regex GetAppViewProfilePattern();
    }
}
