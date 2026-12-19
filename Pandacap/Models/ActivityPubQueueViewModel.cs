using Microsoft.FSharp.Collections;

namespace Pandacap.Models
{
    public record ActivityPubQueueViewModel
    {
        public record InboundGroup
        {
            public required DateOnly Date { get; init; }
            public required string ActivityType { get; init; }
            public required int PendingCount { get; init; }
            public required int Count { get; init; }
        }

        public record OutboundGroup
        {
            public required DateOnly Date { get; init; }
            public required string Host { get; init; }
            public required int Count { get; init; }
        }

        public record BlobAccessGroup
        {
            public required string? UserAgent { get; init; }
            public required string? ExampleIpAddress { get; init; }
            public required int Count { get; init; }
        }

        public required FSharpList<InboundGroup> Inbound;
        public required FSharpList<OutboundGroup> Outbound;

        public required FSharpList<BlobAccessGroup> BlobAccess;

        public int InboundCount => Inbound.Sum(x => x.Count);
        public int OutboundCount => Outbound.Sum(x => x.Count);
    }
}
