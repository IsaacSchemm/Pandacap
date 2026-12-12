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

        public enum RelationshipApprovalStatus
        {
            /// <summary>
            /// The remote actor does not have the equivalent relationship on their end;
            /// they may have rejected (or not yet accepted) a follow request from Pandacap,
            /// or reversed their own follow request.
            /// </summary>
            Unapproved = 0,

            /// <summary>
            /// The remote actor has the equivalent relationship on their end.
            /// </summary>
            Approved = 1,
        }

        public enum RelationshipApprovalCertainty
        {
            /// <summary>
            /// A Follow, Accept(Follow), Reject(Follow), or Undo(Follow) activity has been recieved,
            /// but Pandacap hasn't checked the remote actor's server yet.
            /// </summary>
            Probable = 0,

            /// <summary>
            /// Pandacap has sent a Follow request, but has not recieved an Accept or Reject activity yet.
            /// </summary>
            Pending = 1,

            /// <summary>
            /// Pandacap could not verify the status of the relationship by checking the actor's server,
            /// either because there was an error, or because the actor does not make the relevant list public.
            /// </summary>
            Assumed = 2,

            /// <summary>
            /// The approval status has been confirmed by checking verified data from the remote actor's server.
            /// </summary>
            Verified = 3,
        }

        /// <summary>
        /// The status of the relationship between this actor and the Pandacap actor.
        /// </summary>
        public RelationshipApprovalStatus ApprovalStatus { get; set; }

        /// <summary>
        /// The level of Pandacap's knowledge of the relationship approval status.
        /// </summary>
        public RelationshipApprovalCertainty ApprovalCertainty { get; set; }

        /// <summary>
        /// A parenthetical note about the relationship's approval status. Can be null.
        /// </summary>
        [NotMapped]
        public string? ApprovalStatusNote =>
            (ApprovalStatus, ApprovalCertainty) switch
            {
                (RelationshipApprovalStatus.Approved, RelationshipApprovalCertainty.Verified) => null,
                (RelationshipApprovalStatus.Approved, RelationshipApprovalCertainty.Pending) => "(pending)",
                (RelationshipApprovalStatus.Approved, RelationshipApprovalCertainty.Probable) => "(awaiting refresh)",
                (RelationshipApprovalStatus.Approved, RelationshipApprovalCertainty.Assumed) => null,
                (RelationshipApprovalStatus.Unapproved, RelationshipApprovalCertainty.Verified) => "(unapproved)",
                (RelationshipApprovalStatus.Unapproved, _) => "(likely unapproved)",
                _ => $"({ApprovalStatus} {ApprovalCertainty})"
            };
    }
}
