namespace Pandacap.Database
{
    public class BlobAccessLogEntry
    {
        public Guid BlobAccessLogEntryId { get; set; }

        public string BlobName { get; set; } = "";

        public DateTimeOffset Timestamp { get; set; }

        public string? UserAgent { get; set; }

        public string? IpAddress { get; set; }
    }
}
