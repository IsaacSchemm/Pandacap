namespace Pandacap.ActivityPub.Services

open System
open FSharp.Control
open Newtonsoft.Json.Linq
open Pandacap.ActivityPub.Inbox.Interfaces
open Pandacap.ActivityPub.RemoteObjects.Interfaces
open Pandacap.ActivityPub.Services.Interfaces
open Pandacap.ActivityPub.Models

exception ActivityHostMismatchxception
exception ActivityTemporarilyRejectedException

type CannotFetchObjectException(innerException: exn) =
    inherit exn("Cannot fetch the referenced ActivityPub object", innerException)

type internal ActorListSearchResult =
| Found
| NotFound
| ListIsEmpty
| CannotFetchEntireList

type internal ActivityPubInboxRequestHandler(
    activityPubRemoteActorService: IActivityPubRemoteActorService,
    activityPubRemoteAnnouncementService: IActivityPubRemoteAnnouncementService,
    activityPubRemotePostService: IActivityPubRemotePostService,
    activityPubInboxActionHandler: IActivityPubInboxActionHandler
) =
    let asyncSearchForActor (actor: string) (list: AsyncSeq<string>) = async {
        let needle = new Uri(actor)

        let cachedSequence = AsyncSeq.cache list

        try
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
        with ex ->
            Console.Error.WriteLine(ex)
            return CannotFetchEntireList
    }

    let getHost url = (new Uri(url, UriKind.Absolute)).Host

    interface IActivityPubInboxRequestHandler with
        member _.ProcessInboxMessageAsync(expansionObj, myActorId, cancellationToken) = task {
            let activityId = (expansionObj["@id"]).Value<string>()

            let fetchActorAsync actorId = task {
                try
                    if getHost activityId <> getHost actorId then
                        failwith "Host does not match"

                    let! remoteActor = activityPubRemoteActorService.FetchActorAsync(actorId, cancellationToken)
                    if remoteActor.Id <> actorId then
                        failwith "Actor ID does not match"

                    return remoteActor
                with ex ->
                    return raise (new CannotFetchObjectException(ex))
            }

            let fetchAnnouncementAsync actorId objectId = task {
                try
                    if getHost activityId <> getHost objectId then
                        failwith "Host does not match"

                    let! remoteAnnouncement = activityPubRemoteAnnouncementService.FetchAsync(objectId, cancellationToken)
                    if remoteAnnouncement.Id <> objectId then
                        failwith "Object ID does not match"
                    if remoteAnnouncement.Actor <> actorId then
                        failwith "Actor does not match sender's actor ID"

                    return remoteAnnouncement
                with ex ->
                    return raise (new CannotFetchObjectException(ex))
            }

            let fetchPostAsync actorId objectId = task {
                try
                    if getHost activityId <> getHost objectId then
                        failwith "Host does not match"

                    let! remotePost = activityPubRemotePostService.FetchPostAsync(objectId, cancellationToken)
                    if remotePost.Id <> objectId then
                        failwith "Object ID does not match"
                    if remotePost.AttributedTo.Id <> actorId then
                        failwith "AttributedTo does not match sender's actor ID"

                    return remotePost
                with ex ->
                    return raise (new CannotFetchObjectException(ex))
            }

            let activityTypeString =
                expansionObj["@type"]
                |> Seq.map (fun token -> token.Value<string>())
                |> Seq.head

            let activityType =
                expansionObj["@type"]
                |> Seq.map (fun token -> token.Value<string>())
                |> Seq.choose InboundActivityType.tryParse
                |> Seq.tryHead

            // Extract the ID of the actor field from the expanded JSON-LD object.

            let claimedActorId =
                let obj = Seq.exactlyOne expansionObj["https://www.w3.org/ns/activitystreams#actor"]
                (obj["@id"]).Value<string>()

            // Extract the subject(s) of the activity.

            let objects =
                expansionObj["https://www.w3.org/ns/activitystreams#object"]
                |> Seq.map (fun obj -> {|
                    id = obj["@id"].Value<string>()
                    types = [
                        if not (isNull obj["@type"]) then
                            for token in obj["@type"] do
                                token.Value<string>()
                    ]
                |})
                |> Seq.toList

            let object =
                match objects with
                [single] -> single
                | _ -> failwith "Activity must have exactly one object"

            let targetsMyContent targetObjectId =
                let tryParseUri str =
                    match Uri.TryCreate(str, UriKind.Absolute) with
                    | true, uri -> Some uri
                    | false, _ -> None

                match (tryParseUri targetObjectId, tryParseUri myActorId) with
                | (Some uri, Some me) when uri.Host = me.Host -> true
                | _ -> false

            if activityType <> None then
                match Option.get activityType with
                | Follow ->
                    if object.id = myActorId then
                        // We won't be added to their following collection until we send an Accept activity,
                        // and Follow activities are usually unresolvable, so let's just assume this is really them
                        // and add them to our followers list (which isn't public anyway).

                        let! claimedActor = fetchActorAsync claimedActorId
                        do! activityPubInboxActionHandler.RecordFollowAsync(activityId, claimedActor, cancellationToken)

                | Undo ->
                    if object.types |> Seq.contains("https://www.w3.org/ns/activitystreams#Follow") then
                        do! activityPubInboxActionHandler.EraseFollowAsync(claimedActorId, cancellationToken)

                    // Undos for other activities (Like, Announce, etc.) would only affect
                    // non-public behavior of the application, and are ignored here.

                | Accept ->
                    do! activityPubInboxActionHandler.MarkFollowerAsync(object.id, claimedActorId, true, cancellationToken)

                | Reject ->
                    do! activityPubInboxActionHandler.MarkFollowerAsync(object.id, claimedActorId, false, cancellationToken)

                | Like
                | Bite ->
                    // Record the activity type and add it to Notifications.
                    if targetsMyContent object.id then
                        do! activityPubInboxActionHandler.RecordInteractionAsync(activityId, object.id, claimedActorId, activityTypeString, cancellationToken)

                | Announce ->
                    let! remoteAnnouncement = fetchAnnouncementAsync claimedActorId activityId
                    let! claimedActor = fetchActorAsync claimedActorId

                    for targetObjectId in remoteAnnouncement.ObjectIds do
                        do! activityPubInboxActionHandler.RecordAnnouncementAsync(claimedActor, activityId, targetObjectId, cancellationToken)// If it claims to be an Announce of one of our posts, add it to the Notifications section.

                        if targetsMyContent targetObjectId then
                            do! activityPubInboxActionHandler.RecordInteractionAsync(activityId, targetObjectId, claimedActorId, activityTypeString, cancellationToken)

                | Create ->
                    // Fetch the post itself from its original source, and then record it as appropriate.
                    let! remotePost = fetchPostAsync claimedActorId object.id
                    let! claimedActor = fetchActorAsync claimedActorId

                    do! activityPubInboxActionHandler.RecordPostAsync(claimedActor, remotePost, cancellationToken)

                | Update
                | Delete ->
                    if object.id = claimedActorId then
                        if activityType = Some Update then
                            let! claimedActor = activityPubRemoteActorService.FetchActorAsync(claimedActorId, cancellationToken)
                            do! activityPubInboxActionHandler.UpdateRemoteActorAsync(claimedActor, cancellationToken)

                        if activityType = Some Delete then
                            do! activityPubInboxActionHandler.MarkFollowerAsync(object.id, claimedActorId, false, cancellationToken)
                            do! activityPubInboxActionHandler.EraseFollowAsync(claimedActorId, cancellationToken)

                    let! known = activityPubInboxActionHandler.IsPostKnownAsync(object.id, cancellationToken)
                    if known then
                        try
                            // If this update is to a post we have recorded somewhere, fetch the new post and update that copy, if appropriate
                            let! remotePost = fetchPostAsync claimedActorId object.id
                            let! claimedActor = activityPubRemoteActorService.FetchActorAsync(claimedActorId, cancellationToken)
                            do! activityPubInboxActionHandler.UpdatePostAsync(claimedActor, remotePost, cancellationToken)
                        with :? CannotFetchObjectException ->
                            // If this update is to a post we have recorded somewhere, delete it, if appropriate.
                            do! activityPubInboxActionHandler.ErasePostAsync(claimedActorId, object.id, cancellationToken)

                | _ -> ()

            ()
        }
