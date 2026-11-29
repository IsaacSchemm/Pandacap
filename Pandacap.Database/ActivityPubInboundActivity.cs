namespace Pandacap.Database
{
    public class ActivityPubInboundActivity
    {
        public Guid Id { get; set; }

        public string JsonBody { get; set; } = "{}";

        public bool Verified { get; set; }

        public DateTimeOffset StoredAt { get; set; }
    }
}
