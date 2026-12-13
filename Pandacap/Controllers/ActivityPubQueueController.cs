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
            var cutoff = DateTimeOffset.UtcNow.AddDays(-5).Date;

            var inbound = await pandacapDbContext.ActivityPubInboundActivities
                .Where(a => a.ReceivedAt >= cutoff)
                .Select(a => new
                {
                    a.ReceivedAt,
                    a.ProcessedAt,
                    a.ActivityType
                })
                .AsAsyncEnumerable()
                .GroupBy(t => new
                {
                    Date = DateOnly.FromDateTime(t.ReceivedAt.UtcDateTime),
                    t.ActivityType
                })
                .Select(t => new ActivityPubQueueViewModel.InboundGroup
                {
                    Date = t.Key.Date,
                    ActivityType = t.Key.ActivityType,
                    PendingCount = t.Count(a => a.ProcessedAt == null),
                    Count = t.Count()
                })
                .OrderBy(t => t.Date)
                .ThenBy(t => t.ActivityType)
                .ToListAsync(cancellationToken);

            var outbound = await pandacapDbContext.ActivityPubOutboundActivities
                .Where(a => a.StoredAt >= cutoff)
                .Select(a => new
                {
                    a.StoredAt,
                    a.Inbox
                })
                .AsAsyncEnumerable()
                .GroupBy(t => new
                {
                    Date = DateOnly.FromDateTime(t.StoredAt.UtcDateTime),
                    Host = Uri.TryCreate(t.Inbox, UriKind.Absolute, out Uri? uri)
                        ? uri.Host
                        : t.Inbox
                })
                .Select(t => new ActivityPubQueueViewModel.OutboundGroup
                {
                    Date = t.Key.Date,
                    Host = t.Key.Host,
                    Count = t.Count()
                })
                .OrderBy(t => t.Date)
                .ThenBy(t => t.Host)
                .ToListAsync(cancellationToken);

            return View(new ActivityPubQueueViewModel
            {
                Inbound = [.. inbound],
                Outbound = [.. outbound]
            });
        }
    }
}
