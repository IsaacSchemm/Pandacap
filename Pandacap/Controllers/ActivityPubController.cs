using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.FSharp.Collections;
using Newtonsoft.Json.Linq;
using Pandacap.ActivityPub.FollowerSynchronization.Interfaces;
using Pandacap.ActivityPub.HttpSignatures.Discovery.Interfaces;
using Pandacap.ActivityPub.HttpSignatures.Validation.Interfaces;
using Pandacap.ActivityPub.HttpSignatures.Validation.Models;
using Pandacap.ActivityPub.JsonLd.Interfaces;
using Pandacap.ActivityPub.Models;
using Pandacap.ActivityPub.Outbox.Interfaces;
using Pandacap.ActivityPub.RemoteObjects.Interfaces;
using Pandacap.ActivityPub.Services;
using Pandacap.ActivityPub.Services.Interfaces;
using Pandacap.Database;
using System.Net;
using System.Text;

namespace Pandacap.Controllers
{
    public class ActivityPubController(
        IActivityPubInboxRequestHandler activityPubInboxRequestHandler,
        IActivityPubInteractionTranslator activityPubInteractionTranslator,
        IActivityPubKeyFinder activityPubKeyFinder,
        IActivityPubOutboxProcessor activityPubOutboxProcessor,
        IActivityPubPostTranslator postTranslator,
        IActivityPubRelationshipListService activityPubRelationshipListService,
        IActivityPubRelationshipTranslator relationshipTranslator,
        IActivityPubSignatureValidator activityPubSignatureValidator,
        IJsonLdExpansionService expansionService,
        PandacapDbContext pandacapDbContext) : Controller
    {
        public async Task<IActionResult> Followers(CancellationToken cancellationToken)
        {
            var followers = await pandacapDbContext.ActivityPubFollowers
                .Where(f => f.ApprovalStatus == RemoteActorRelationship.RelationshipApprovalStatus.Approved)
                .ToListAsync(cancellationToken);

            return Content(
                relationshipTranslator.BuildFollowersCollection(followers),
                "application/activity+json",
                Encoding.UTF8);
        }

        public async Task<IActionResult> Following(CancellationToken cancellationToken)
        {
            var follows = await pandacapDbContext.ActivityPubFollows
                .Where(f => f.ApprovalStatus == RemoteActorRelationship.RelationshipApprovalStatus.Approved)
                .ToListAsync(cancellationToken);

            return Content(
                relationshipTranslator.BuildFollowingCollection(follows),
                "application/activity+json",
                Encoding.UTF8);
        }

        [HttpGet]
        public async Task<IActionResult> Liked(CancellationToken cancellationToken)
        {
            int posts = await pandacapDbContext.ActivityPubFavorites
                .CountAsync(cancellationToken);

            return Content(
                activityPubInteractionTranslator.BuildLikedCollection(
                    posts),
                "application/activity+json",
                Encoding.UTF8);
        }

        [HttpPost]
        public async Task<IActionResult> Inbox(CancellationToken cancellationToken)
        {
            var receivedAt = DateTimeOffset.UtcNow;

            using var sr = new StreamReader(Request.Body);
            string json = await sr.ReadToEndAsync(cancellationToken);

            // Expand JSON-LD
            JObject document = JObject.Parse(json);
            var expansionObj = expansionService.ExpandFirst(document);
            if (expansionObj == null)
                return BadRequest("Could not turn incoming JSON into fully expanded JSON-LD. (Is the context correct?)");

            // Extract the type of the activity
            string activityType = expansionObj["@type"]![0]!.Value<string>()!;

            // Pandacap limits the number of incoming ActivityPub activities per day.
            // Activities are counted together, but different activity types' limits kick in at different times.

            if (ShouldIgnoreActivity(activityType))
                return Accepted();

            if (!await ShouldAcceptActivityAsync(activityType, cancellationToken))
                return StatusCode((int)HttpStatusCode.ServiceUnavailable);

            // Find out which ActivityPub actor they say they are
            string actorId = expansionObj["https://www.w3.org/ns/activitystreams#actor"]![0]!["@id"]!.Value<string>()!;

            // Verify signature
            try
            {
                var validKey = await activityPubKeyFinder
                    .AcquireKeysAsync(Request, cancellationToken)
                    .Where(key => key.Owner == actorId)
                    .Where(key => activityPubSignatureValidator.VerifyRequestSignature(Request, key) == VerificationResult.SuccessfullyVerified)
                    .FirstOrDefaultAsync(cancellationToken);

                if (validKey == null)
                    return Unauthorized("Could not verify signature.");
            }
            catch (Exception)
            {
                return Unauthorized("Could not attempt to verify signature.");
            }

            pandacapDbContext.ActivityPubInboundActivities.Add(new()
            {
                Id = Guid.NewGuid(),
                ActivityType = activityType,
                JsonBody = json,
                ReceivedAt = receivedAt,
                HttpSignatureVerified = true
            });

            await pandacapDbContext.SaveChangesAsync(cancellationToken);

            return Accepted();
        }

        [HttpGet]
        public async Task<IActionResult> Outbox(CancellationToken cancellationToken)
        {
            int count = await pandacapDbContext.Posts.CountAsync(cancellationToken);
            return Content(
                postTranslator.BuildOutboxCollection(
                    count),
                "application/activity+json",
                Encoding.UTF8);
        }

        [HttpGet]
        public async Task<IActionResult> Follow(Guid id, CancellationToken cancellationToken)
        {
            var follow = await pandacapDbContext.ActivityPubFollows
                .Where(f => f.FollowGuid == id)
                .SingleOrDefaultAsync(cancellationToken);

            if (follow == null)
                return NotFound();

            return Content(
                relationshipTranslator.BuildFollow(
                    follow.FollowGuid,
                    follow.ActorId),
                "application/activity+json",
                Encoding.UTF8);
        }

        [HttpGet]
        public async Task<IActionResult> Like(Guid id, CancellationToken cancellationToken)
        {
            var post = await pandacapDbContext.ActivityPubFavorites
                .Where(a => a.Id == id)
                .SingleOrDefaultAsync(cancellationToken);

            if (post == null)
                return NotFound();

            return Content(
                activityPubInteractionTranslator.BuildLike(
                    id,
                    post.ObjectId),
                "application/activity+json",
                Encoding.UTF8);
        }

        [HttpPost]
        public async Task ProcessActivity(Guid id, CancellationToken cancellationToken)
        {
            var activity = await pandacapDbContext.ActivityPubInboundActivities
                .Where(a => a.Id == id)
                .FirstOrDefaultAsync(cancellationToken);

            if (activity == null || activity.ProcessedAt != null)
                return;

            // Expand JSON-LD
            JObject document = JObject.Parse(activity.JsonBody);
            var expansionObj = expansionService.ExpandFirst(document);
            if (expansionObj == null)
                return;

            await activityPubInboxRequestHandler.ProcessInboxMessageAsync(
                expansionObj,
                ActivityPubHostInformation.ActorId,
                cancellationToken);

            activity.ProcessedAt = DateTimeOffset.UtcNow;

            await pandacapDbContext.SaveChangesAsync(cancellationToken);
        }

        [HttpPost]
        public async Task SendActivity(Guid id, CancellationToken cancellationToken) =>
            await activityPubOutboxProcessor.AttemptToSendPendingActivityAsync(
                id,
                cancellationToken);

        [HttpPost]
        public async Task UpdateRelationshipStatus(string actorId, CancellationToken cancellationToken)
        {
            await foreach (var follower in pandacapDbContext.ActivityPubFollowers
                .Where(f => f.ActorId == actorId)
                .AsAsyncEnumerable())
            {
                if (follower.ApprovalCertainty == RemoteActorRelationship.RelationshipApprovalCertainty.Probable)
                {
                    var result = await activityPubRelationshipListService.SearchRemoteFollowingAsync(
                        follower.ActorId,
                        ActivityPubHostInformation.ActorId,
                        cancellationToken);

                    switch (result)
                    {
                        case RelationshipListCheckResult.Found:
                            follower.ApprovalStatus = RemoteActorRelationship.RelationshipApprovalStatus.Approved;
                            follower.ApprovalCertainty = RemoteActorRelationship.RelationshipApprovalCertainty.Verified;
                            break;

                        case RelationshipListCheckResult.NotFound:
                            follower.ApprovalStatus = RemoteActorRelationship.RelationshipApprovalStatus.Unapproved;
                            follower.ApprovalCertainty = RemoteActorRelationship.RelationshipApprovalCertainty.Verified;
                            break;

                        case RelationshipListCheckResult.CouldNotEnumerate:
                        case RelationshipListCheckResult.NoActors:
                        case RelationshipListCheckResult.OneActor:
                            follower.ApprovalCertainty = RemoteActorRelationship.RelationshipApprovalCertainty.Assumed;
                            break;
                    }

                    await pandacapDbContext.SaveChangesAsync(cancellationToken);
                }
            }

            await foreach (var follow in pandacapDbContext.ActivityPubFollows
                .Where(f => f.ActorId == actorId)
                .AsAsyncEnumerable())
            {
                if (follow.ApprovalCertainty == RemoteActorRelationship.RelationshipApprovalCertainty.Probable)
                {
                    var result = await activityPubRelationshipListService.SearchRemoteFollowersAsync(
                        follow.ActorId,
                        ActivityPubHostInformation.ActorId,
                        cancellationToken);

                    switch (result)
                    {
                        case RelationshipListCheckResult.Found:
                            follow.ApprovalStatus = RemoteActorRelationship.RelationshipApprovalStatus.Approved;
                            follow.ApprovalCertainty = RemoteActorRelationship.RelationshipApprovalCertainty.Verified;
                            break;

                        case RelationshipListCheckResult.NotFound:
                            follow.ApprovalStatus = RemoteActorRelationship.RelationshipApprovalStatus.Unapproved;
                            follow.ApprovalCertainty = RemoteActorRelationship.RelationshipApprovalCertainty.Verified;
                            break;

                        case RelationshipListCheckResult.CouldNotEnumerate:
                        case RelationshipListCheckResult.NoActors:
                        case RelationshipListCheckResult.OneActor:
                            follow.ApprovalCertainty = RemoteActorRelationship.RelationshipApprovalCertainty.Assumed;
                            break;
                    }

                    await pandacapDbContext.SaveChangesAsync(cancellationToken);
                }
            }
        }

        public static class ActivityTypeCategories
        {
            private static readonly FSharpSet<string> High = [
                "https://www.w3.org/ns/activitystreams#Follow",
                "https://www.w3.org/ns/activitystreams#Undo",
                "https://www.w3.org/ns/activitystreams#Accept",
                "https://www.w3.org/ns/activitystreams#Reject",
                "https://www.w3.org/ns/activitystreams#Create",
                "https://www.w3.org/ns/activitystreams#Update"
            ];

            private static readonly FSharpSet<string> Medium = [
                "https://www.w3.org/ns/activitystreams#Delete"
            ];

            private static readonly FSharpSet<string> Low = [
                "https://www.w3.org/ns/activitystreams#Like",
                "https://www.w3.org/ns/activitystreams#Announce",
                "https://ns.mia.jetzt/as#Bite"
            ];

            public static readonly FSharpSet<string> All = [.. High, .. Medium, .. Low];

            public static int GetNewActivityRejectionCount(string newActivityType) =>
                High.Contains(newActivityType) ? 500
                : Low.Contains(newActivityType) ? 100
                : 300;
        }

        private async Task<bool> ShouldAcceptActivityAsync(
            string activityType,
            CancellationToken cancellationToken)
        {
            var today = DateTime.UtcNow.Date;

            var activityCount = await pandacapDbContext.ActivityPubInboundActivities
                .Where(a => a.ReceivedAt >= today)
                .CountAsync(cancellationToken);

            var threshold = ActivityTypeCategories.GetNewActivityRejectionCount(activityType);

            return activityCount < threshold;
        }

        private static bool ShouldIgnoreActivity(string activityType) =>
            !ActivityTypeCategories.All.Contains(activityType);
    }
}
