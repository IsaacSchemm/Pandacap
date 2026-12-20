using Pandacap.ATProto.FollowerEnumeration.Interfaces;
using Pandacap.ATProto.Models;
using Pandacap.ATProto.Services.Interfaces;
using Pandacap.UI.Badges;
using Pandacap.UI.Elements;
using System.Runtime.CompilerServices;

namespace Pandacap.ATProto.FollowerEnumeration
{
    internal class BlueskyFollowerService(
        IBlueskyService blueskyService,
        IConstellationService constellationService,
        IDIDResolver didResolver) : IBlueskyFollowerService
    {
        private async IAsyncEnumerable<IFollower> GetFollowersAsync(
            string did,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await foreach (var link in constellationService.GetLinksAsync(did, "app.bsky.graph.follow", ".subject"))
            {
                IFollower follower;

                try
                {
                    var document = await didResolver.ResolveAsync(link.Components.DID, cancellationToken);
                    var profile = await blueskyService.GetProfileAsync(document.PDS, link.Components.DID, cancellationToken);
                    follower = new BlueskyFollower(profile);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(ex);
                    continue;
                }

                yield return follower;
            }
        }

        IAsyncEnumerable<IFollower> IBlueskyFollowerService.GetFollowersAsync(string did) =>
            GetFollowersAsync(did);

        private class BlueskyFollower(ATProtoRecord<BlueskyProfile> profile) : IFollower
        {
            public Badge Badge => Badges.ATProto;

            public string? LinkUrl => $"/ATProto/ViewBlueskyProfile?did={profile.Ref.Uri.Components.DID}";

            public string Username => profile.Value.DisplayName;

            public string? IconUrl => $"/ATProto/GetBlob?did={profile.Ref.Uri.Components.DID}&cid={profile.Value.AvatarCID}";
        }
    }
}
