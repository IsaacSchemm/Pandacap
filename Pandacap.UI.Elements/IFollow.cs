using Pandacap.UI.Badges;

namespace Pandacap.UI.Elements
{
    /// <summary>
    /// A user or feed which the Pandacap admin is following, as shown in the UI.
    /// </summary>
    public interface IFollow
    {
        /// <summary>
        /// A badge that shows the origin of a remote user or feed.
        /// </summary>
        Badge Badge { get; }

        /// <summary>
        /// Whether this user or feed can be shown in the public list of followed users.
        /// </summary>
        bool Public { get; }

        /// <summary>
        /// The last known date/time at which this user or feed posted new content.
        /// </summary>
        DateTimeOffset LastActive { get; set; }

        /// <summary>
        /// A URL where unauthenticated users can view this user or feed, if any.
        /// </summary>
        string? LinkUrl { get; }

        /// <summary>
        /// A name for this user or feed.
        /// </summary>
        string Username { get; }

        /// <summary>
        /// An avatar associated with this user or feed, if any.
        /// </summary>
        string? IconUrl { get; }

        /// <summary>
        /// Whether the content from this user that shows up in Pandacap's inbox is filtered in some way (for example, by hiding reposts).
        /// </summary>
        bool Filtered { get; }

        /// <summary>
        /// The status of the relationship between this actor and the Pandacap actor, if applicable.
        /// </summary>
        RemoteRelationshipStatus RemoteRelationshipStatus { get; }
    }

    public static class FollowExtensions
    {
        /// <summary>
        /// Determines whether Pandacap considers the user to be "recently active".
        /// </summary>
        /// <param name="follow">The user or feed</param>
        public static bool IsRecentlyActive(this IFollow follow) =>
            follow.LastActive > DateTimeOffset.UtcNow.AddDays(-14);

        /// <summary>
        /// Marks the user's last active time as the given time, unless it is
        /// before the currently marked last active time for that user. Does
        /// not persist changes to the data store.
        /// </summary>
        /// <param name="follow">The user or feed</param>
        /// <param name="timestamp">The possible new timestamp</param>
        public static void UpdateLastActive(this IFollow follow, DateTimeOffset timestamp)
        {
            if (follow.LastActive < timestamp)
                follow.LastActive = timestamp;
        }
    }
}
