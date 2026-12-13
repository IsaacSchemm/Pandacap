using Pandacap.ActivityPub.Models.Interfaces;

namespace Pandacap.Database
{
    /// <summary>
    /// An ActivityPub actor who is following this Pandacap actor.
    /// </summary>
    public class ActivityPubFollower : RemoteActorRelationship, IActivityPubFollower { }
}
