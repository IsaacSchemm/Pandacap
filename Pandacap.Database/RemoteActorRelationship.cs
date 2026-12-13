using Pandacap.UI.Elements;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Pandacap.Database
{
    /// <summary>
    /// A relationship of some sort between Pandacap and a remote ActivityPub actor.
    /// </summary>
    public abstract class RemoteActorRelationship
    {
        /// <summary>
        /// The actor's ActivityPub ID / URL.
        /// </summary>
        [Key]
        public string ActorId { get; set; } = "";

        /// <summary>
        /// The date/time when the Pandacap admin added this actor to the relevant list.
        /// </summary>
        public DateTimeOffset AddedAt { get; set; }

        /// <summary>
        /// The URL of the actor's ActivityPub inbox.
        /// </summary>
        public string Inbox { get; set; } = "";

        /// <summary>
        /// The URL of the actor's ActivityPub instance's shared inbox, if any.
        /// </summary>
        public string? SharedInbox { get; set; }

        /// <summary>
        /// The actor's username, if any.
        /// </summary>
        public string? PreferredUsername { get; set; }

        /// <summary>
        /// The URL of the actor's avatar, if any.
        /// </summary>
        public string? IconUrl { get; set; }

        /// <summary>
        /// The URL of the actor's profile page, if any.
        /// </summary>
        public string? Url { get; set; }

        /// <summary>
        /// The status of the relationship between this actor and the Pandacap actor.
        /// </summary>
        public RemoteRelationshipStatus RemoteRelationshipStatus { get; set; }

        /// <summary>
        /// A parenthetical note about the relationship's approval status. Can be null.
        /// </summary>
        [NotMapped]
        public string? ApprovalStatusNote
        {
            get
            {
                if (RemoteRelationshipStatus.IsPending()) return "(pending)";
                if (RemoteRelationshipStatus.IsAbsent()) return "(absent)";

                return null;
            }
        }
    }
}
