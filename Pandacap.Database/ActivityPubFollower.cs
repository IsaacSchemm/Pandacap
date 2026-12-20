using Pandacap.ActivityPub.Models.Interfaces;
using Pandacap.UI.Badges;
using Pandacap.UI.Elements;

namespace Pandacap.Database
{
    /// <summary>
    /// An ActivityPub actor who is following this Pandacap actor.
    /// </summary>
    public class ActivityPubFollower : RemoteActorRelationship, IActivityPubFollower, IFollower
    {
        Badge IFollower.Badge => Badges.ActivityPub;

        string? IFollower.LinkUrl => Url ?? ActorId;

        string IFollower.Username => PreferredUsername ?? ActorId;
    }
}
