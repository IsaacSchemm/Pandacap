using Pandacap.UI.Badges;

namespace Pandacap.UI.Elements
{
    /// <summary>
    /// A user who follows the Pandacap admin, as shown in the UI.
    /// </summary>
    public interface IFollower
    {
        /// <summary>
        /// A badge that shows the origin of a remote user or feed.
        /// </summary>
        Badge Badge { get; }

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
    }
}
