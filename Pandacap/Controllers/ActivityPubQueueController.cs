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
            var inbound = await pandacapDbContext.ActivityPubInboundActivities
                .Select(a => new
                {
                    a.ProcessedAt,
                    a.ActivityType
                })
                .AsAsyncEnumerable()
                .GroupBy(t => t.ActivityType)
                .Select(t => new ActivityPubQueueViewModel.InboundGroup
                {
                    ActivityType = t.Key,
                    PendingCount = t.Count(a => a.ProcessedAt == null),
                    Count = t.Count()
                })
                .ToListAsync(cancellationToken);

            var outbound = await pandacapDbContext.ActivityPubOutboundActivities
                .Select(a => a.Inbox)
                .AsAsyncEnumerable()
                .GroupBy(inbox => Uri.TryCreate(inbox, UriKind.Absolute, out Uri? uri)
                    ? uri.Host
                    : inbox)
                .Select(t => new ActivityPubQueueViewModel.OutboundGroup
                {
                    Domain = t.Key,
                    Count = t.Count()
                })
                .ToListAsync(cancellationToken);

            return View(new ActivityPubQueueViewModel
            {
                Inbound = [.. inbound],
                Outbound = [.. outbound]
            });
        }
    }
}
