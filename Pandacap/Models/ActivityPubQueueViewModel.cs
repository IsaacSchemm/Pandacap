using Pandacap.Database;

namespace Pandacap.Models
{
    public class ActivityPubQueueViewModel
    {
        public required IReadOnlyList<(string ActivityType, int Count)> InboundActivityTypeCounts;
        public required IReadOnlyList<(string? Domain, int Count)> OutboundInboxDomainCounts;

        public int InboundCount => InboundActivityTypeCounts.Sum(x => x.Count);
        public int OutboundCount => OutboundInboxDomainCounts.Sum(x => x.Count);
    }
}
