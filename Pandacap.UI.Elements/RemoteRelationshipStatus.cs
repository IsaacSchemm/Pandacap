using Microsoft.FSharp.Collections;

namespace Pandacap.UI.Elements
{
    public enum RemoteRelationshipStatus
    {
        /// <summary>
        /// This relationship is likely present on the remote server, but this has not yet been confirmed.
        /// </summary>
        PendingPresent = 0,

        /// <summary>
        /// This relationship is present on the remote server.
        /// </summary>
        ConfirmedPresent = 1,

        /// <summary>
        /// This relationship is assumed to be present on the remote server, but Pandacap is unable to verify it;
        /// this could be because of an error, or because the remote actor does not make their relationships public.
        /// </summary>
        AssumedPresent = 2,

        /// <summary>
        /// This relationship is likely missing on the remote server, but this has not yet been confirmed.
        /// </summary>
        PendingAbsent = 3,

        /// <summary>
        /// This relationship is absent on the remote server; they may have rejected (or not yet accepted)
        /// a follow request from Pandacap, or reversed their own follow request.
        /// </summary>
        ConfirmedAbsent = 4,

        /// <summary>
        /// This relationship is assumed to be missing on the remote server, but Pandacap is unable to verify it;
        /// this could be because of an error, because Pandacap has sent a Follow request but has not recieved an
        /// Accept or Reject activity yet, or because the remote actor does not make their relationships public.
        /// </summary>
        AssumedAbsent = 5,

        /// <summary>
        /// This type of relationship is one-way; it does not exist on the remote server.
        /// </summary>
        NotApplicable = 6,
    }

    public static class RemoteRelationshipStatusExtensions
    {
        private static readonly FSharpSet<RemoteRelationshipStatus> Present = [
            RemoteRelationshipStatus.ConfirmedPresent,
            RemoteRelationshipStatus.PendingPresent,
            RemoteRelationshipStatus.AssumedPresent
        ];

        private static readonly FSharpSet<RemoteRelationshipStatus> Absent = [
            RemoteRelationshipStatus.ConfirmedAbsent,
            RemoteRelationshipStatus.PendingAbsent,
            RemoteRelationshipStatus.AssumedAbsent
        ];

        private static readonly FSharpSet<RemoteRelationshipStatus> Pending = [
            RemoteRelationshipStatus.PendingPresent,
            RemoteRelationshipStatus.PendingAbsent
        ];

        public static bool IsPresent(this RemoteRelationshipStatus status) =>
            Present.Contains(status);

        public static bool IsAbsent(this RemoteRelationshipStatus status) =>
            Absent.Contains(status);

        public static bool IsPending(this RemoteRelationshipStatus status) =>
            Pending.Contains(status);
    }
}
