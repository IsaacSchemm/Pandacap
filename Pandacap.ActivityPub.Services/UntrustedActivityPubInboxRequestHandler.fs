namespace Pandacap.ActivityPub.Services

open System
open FSharp.Control
open Newtonsoft.Json.Linq
open Pandacap.ActivityPub.Inbox.Interfaces
open Pandacap.ActivityPub.RemoteObjects.Interfaces
open Pandacap.ActivityPub.Services.Interfaces

type internal ActorListSearchResult =
| Found
| NotFound
| ListIsEmpty

type internal UntrustedActivityPubInboxRequestHandler(
    activityPubRemoteActorService: IActivityPubRemoteActorService,
    activityPubRemotePostService: IActivityPubRemotePostService,
    activityPubInboxActionHandler: IActivityPubInboxActionHandler
) =
    let asyncSearchForActor (actor: string) (list: AsyncSeq<string>) = async {
        let needle = new Uri(actor)

        let cachedSequence = AsyncSeq.cache list

        let! present =
            cachedSequence
            |> AsyncSeq.choose (fun id ->
                match Uri.TryCreate(id, UriKind.Absolute) with
                | (true, uri) -> Some uri
                | (false, _) -> None)
            |> AsyncSeq.contains needle

        if present then
            return Found
        else
            let! empty = AsyncSeq.isEmpty cachedSequence

            if empty
            then return ListIsEmpty
            else return NotFound
    }

    let fetchPostAsync actorId objectId cancellationToken = task {
        let! remotePost = activityPubRemotePostService.FetchPostAsync(objectId, cancellationToken)
        if remotePost.AttributedTo.Id <> actorId then
            failwith "AttributedTo does not match sender's actor ID"

        return remotePost
    }

    interface IActivityPubInboxRequestHandler with
        member _.ProcessInboxMessageAsync(expansionObj, myActorId, cancellationToken) = task {
            // Extract the ID of the actor field from the expanded JSON-LD object.

            let claimedActorObject = Seq.exactlyOne expansionObj["https://www.w3.org/ns/activitystreams#actor"]
            let claimedActorId = (claimedActorObject["@id"]).Value<string>()

            // Fetch the actor that this activity claims to be from.

            let! claimedActor = activityPubRemoteActorService.FetchActorAsync(claimedActorId, cancellationToken)

            if claimedActor.Id = claimedActorId then
                // Determine the activity type.

                let activityId = (expansionObj["@id"]).Value<string>()
                let activityType = (Seq.exactlyOne expansionObj["@type"]).Value<string>()

                // Extract the subject(s) of the activity.

                let getId (object: JToken) = object["@id"].Value<string>()
                let getTypes (object: JToken) = seq {
                    if not (isNull object["@type"]) then
                        for token in object["@type"] do
                            token.Value<string>()
                }

                let objects =
                    expansionObj["https://www.w3.org/ns/activitystreams#object"]
                    |> Seq.map (fun obj -> {|
                        id = getId obj
                        types = getTypes obj
                    |})
                    |> Seq.toList

                let targetsMyContent targetObjectId =
                    let tryParseUri str =
                        match Uri.TryCreate(str, UriKind.Absolute) with
                        | true, uri -> Some uri
                        | false, _ -> None

                    match (tryParseUri targetObjectId, tryParseUri myActorId) with
                    | (Some uri, Some me) when uri.Host = me.Host -> true
                    | _ -> false

                match activityType with
                | "https://www.w3.org/ns/activitystreams#Follow" ->
                    let target = Seq.exactlyOne objects

                    if target.id = myActorId then
                        // We won't be added to their following collection until we send an Accept activity,
                        // and Follow activities are usually unresolvable, so let's just assume this is really them
                        // and add them to our followers list (which isn't public anyway).
                    
                        do! activityPubInboxActionHandler.RecordFollowAsync(activityId, claimedActor, cancellationToken)

                | "https://www.w3.org/ns/activitystreams#Undo" ->
                    for object in objects do
                        if object.types |> Seq.contains("https://www.w3.org/ns/activitystreams#Follow") then
                            // Enumerate all actors that this actor still follows;
                            // if we're not on it, then remove them from the list of users who follow us.

                            let! result =
                                activityPubRemoteActorService.FetchFollowingAsync(claimedActor)
                                |> asyncSearchForActor myActorId

                            match result with
                            | Found ->
                                ()
                            | NotFound
                            | ListIsEmpty ->
                                do! activityPubInboxActionHandler.EraseFollowAsync(claimedActorId, cancellationToken)

                        // Pandacap does not honor Undos for other activities (Like, Announce, etc.) without a validated HTTP signature.

                | "https://www.w3.org/ns/activitystreams#Accept" ->
                    for object in objects do
                        // Check to see if we're on the remote actor's list of users who follow them.
                        // If we are, mark our follow request as accepted; if not, mark it as not accepted.

                        let! result =
                            activityPubRemoteActorService.FetchFollowersAsync(claimedActor)
                            |> asyncSearchForActor myActorId

                        match result with
                        | Found
                        | ListIsEmpty ->
                            // Mark our following record for this user "accepted"
                            do! activityPubInboxActionHandler.MarkFollowerAsync(object.id, claimedActorId, true, cancellationToken)
                        | NotFound ->
                            // Mark our following record for this user "not accepted"
                            do! activityPubInboxActionHandler.MarkFollowerAsync(object.id, claimedActorId, true, cancellationToken)

                | "https://www.w3.org/ns/activitystreams#Like"
                | "https://www.w3.org/ns/activitystreams#Dislike"
                | "https://www.w3.org/ns/activitystreams#Flag"
                | "https://www.w3.org/ns/activitystreams#Listen"
                | "https://www.w3.org/ns/activitystreams#Read"
                | "https://www.w3.org/ns/activitystreams#View"
                | "https://ns.mia.jetzt/as#Bite" ->
                    for targetObjectId in activityPubRemotePostService.GetAnnouncementSubjectIds(expansionObj) do
                        // For all of these activities: record the activity type and add it to Notifications (without verifying that it was real)
                        // (Untested)
                        if targetsMyContent targetObjectId then
                            do! activityPubInboxActionHandler.RecordInteractionAsync(activityId, targetObjectId, claimedActorId, activityType, cancellationToken)

                | "https://www.w3.org/ns/activitystreams#Announce" ->
                    let outbox =
                        activityPubRemoteActorService.FetchOutboxAsync(claimedActor)
                        |> AsyncSeq.cache

                    for targetObjectId in activityPubRemotePostService.GetAnnouncementSubjectIds(expansionObj) do
                        // Look for a matching activity in the actor's outbox.
                        // (Untested)
                        let! existsInOutbox =
                            outbox
                            |> AsyncSeq.take 10
                            |> AsyncSeq.contains {
                                ActivityType = activityType
                                Target = targetObjectId
                            }

                        if existsInOutbox then
                            do! activityPubInboxActionHandler.RecordAnnouncementAsync(claimedActor, activityId, targetObjectId, cancellationToken)

                            // If it's an Announce of one of our posts, add it to the Notifications section as well

                            if targetsMyContent targetObjectId then
                                do! activityPubInboxActionHandler.RecordInteractionAsync(activityId, targetObjectId, claimedActorId, activityType, cancellationToken)

                | "https://www.w3.org/ns/activitystreams#Create" ->
                    for object in objects do
                        // As long as we can fetch the post, then add it to the inbox (or whatever other place it's appropriate)
                        let! remotePost = fetchPostAsync claimedActorId (object.id) cancellationToken
                        do! activityPubInboxActionHandler.RecordPostAsync(claimedActor, remotePost, cancellationToken)

                | "https://www.w3.org/ns/activitystreams#Update" ->
                    for object in objects do
                        // If this update is to a Person object, update any matching follow and follower records
                        if object.types |> Seq.contains("https://www.w3.org/ns/activitystreams#Person") && object.id = claimedActorId then
                            do! activityPubInboxActionHandler.UpdateRemoteActorAsync(claimedActor, cancellationToken)

                        let! known = activityPubInboxActionHandler.IsPostKnownAsync(object.id, cancellationToken)
                        if known then
                            // If this update is to a post we have recorded somewhere, fetch the new post and update that copy, if appropriate
                            let! remotePost = fetchPostAsync claimedActorId (object.id) cancellationToken
                            do! activityPubInboxActionHandler.UpdatePostAsync(claimedActor, remotePost, cancellationToken)

                | "https://www.w3.org/ns/activitystreams#Delete" ->
                    for object in objects do
                        let! known = activityPubInboxActionHandler.IsPostKnownAsync(object.id, cancellationToken)
                        if known then
                            try
                                // Fetch the post. If it succeeds, do not delete it.
                                let! remotePost = fetchPostAsync claimedActorId (object.id) cancellationToken
                                ignore remotePost
                            with _ ->
                                // If this update is to a post we have recorded somewhere, delete it, if appropriate
                                do! activityPubInboxActionHandler.ErasePostAsync(claimedActorId, object.id, cancellationToken)

                | _ -> ()

            ()
        }
