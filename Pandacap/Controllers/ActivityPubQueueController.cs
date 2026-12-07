using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Pandacap.Database;
using Pandacap.Models;

namespace Pandacap.Controllers
{
    [Authorize]
    public class ActivityPubQueueController(
        PandacapDbContext pandacapDbContext) : Controller
    {
        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            var inboundActivityTypeCounts = await pandacapDbContext.ActivityPubInboundActivities
                .Where(a => a.ProcessedAt == null)
                .Select(a => a.ActivityType)
                .AsAsyncEnumerable()
                .GroupBy(t => t)
                .Select(t => (t.Key, t.Count()))
                .ToListAsync(cancellationToken);

            var outboundInboxDomainCounts = await pandacapDbContext.ActivityPubOutboundActivities
                .Select(a => a.Inbox)
                .AsAsyncEnumerable()
                .GroupBy(inbox =>
                    Uri.TryCreate(inbox, UriKind.Absolute, out Uri? uri)
                    ? uri.Host
                    : null)
                .Select(t => (t.Key, t.Count()))
                .ToListAsync(cancellationToken);

            return View(new ActivityPubQueueViewModel
            {
                InboundActivityTypeCounts = inboundActivityTypeCounts,
                OutboundInboxDomainCounts = outboundInboxDomainCounts
            });
        }
    }
}
