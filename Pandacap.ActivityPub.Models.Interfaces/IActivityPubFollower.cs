namespace Pandacap.ActivityPub.Models.Interfaces
{
    /// <summary>
    /// A user who is following this ActivityPub user.
    /// </summary>
    public interface IActivityPubFollower
    {
        string ActorId { get; }
    }
}
