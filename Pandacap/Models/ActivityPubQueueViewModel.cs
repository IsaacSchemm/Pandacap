using Microsoft.FSharp.Collections;

namespace Pandacap.Models
{
    public record ActivityPubQueueViewModel
    {
        public record InboundGroup
        {
            public required string ActivityType { get; init; }
            public required int PendingCount { get; init; }
            public required int Count { get; init; }
        }

        public record OutboundGroup
        {
            public required string Domain { get; init; }
            public required int Count { get; init; }
        }

        public required FSharpList<InboundGroup> Inbound;
        public required FSharpList<OutboundGroup> Outbound;

        public int InboundCount => Inbound.Sum(x => x.Count);
        public int OutboundCount => Outbound.Sum(x => x.Count);
    }
}
