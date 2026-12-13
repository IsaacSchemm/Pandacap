namespace Pandacap.Database
{
    /// <summary>
    /// An ActivityPub activity that was received from a remote server and is queued for processing.
    /// </summary>
    public class ActivityPubInboundActivity
    {
        public Guid Id { get; set; }

        public string ActivityType { get; set; } = "";

        public string JsonBody { get; set; } = "{}";

        public bool HttpSignatureVerified { get; set; }

        public DateTimeOffset ReceivedAt { get; set; }

        public DateTimeOffset? ProcessedAt { get; set; }

        public bool Error { get; set; } = false;

        public string? ErrorMessage { get; set; }
    }
}
