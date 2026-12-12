using Pandacap.ActivityPub.FollowerSynchronization.Interfaces;
using Pandacap.ActivityPub.RemoteObjects.Interfaces;
using Pandacap.ActivityPub.RemoteObjects.Models;

namespace Pandacap.ActivityPub.FollowerSynchronization
{
    internal class ActivityPubRelationshipListService(
        IActivityPubRemoteActorService activityPubRemoteActorService) : IActivityPubRelationshipListService
    {
        public Task<RelationshipListCheckResult> SearchRemoteFollowersAsync(
            string remoteActorId,
            string searchForActorId,
            CancellationToken cancellationToken)
        =>
            SearchAsync(
                remoteActorId,
                activityPubRemoteActorService.FetchFollowersAsync,
                searchForActorId,
                cancellationToken);

        public Task<RelationshipListCheckResult> SearchRemoteFollowingAsync(
            string remoteActorId,
            string searchForActorId,
            CancellationToken cancellationToken)
        =>
            SearchAsync(
                remoteActorId,
                activityPubRemoteActorService.FetchFollowingAsync,
                searchForActorId,
                cancellationToken);

        private async Task<RelationshipListCheckResult> SearchAsync(
            string remoteActorId,
            Func<RemoteActor, IAsyncEnumerable<string>> generateAsyncSeq,
            string needle,
            CancellationToken cancellationToken)
        {
            try
            {
                var actor = await activityPubRemoteActorService.FetchActorAsync(
                    remoteActorId,
                    cancellationToken);

                var seen = new HashSet<string>();

                await foreach (var item in generateAsyncSeq(actor).WithCancellation(cancellationToken))
                {
                    if (item == needle)
                    {
                        return RelationshipListCheckResult.Found;
                    }

                    seen.Add(item);
                }

                return seen.Count switch
                {
                    0 => RelationshipListCheckResult.NoActors,
                    1 => RelationshipListCheckResult.OneActor,
                    _ => RelationshipListCheckResult.NotFound
                };
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return RelationshipListCheckResult.CouldNotEnumerate;
            }
        }
    }
}
