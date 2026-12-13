namespace Pandacap.ActivityPub.Services

open System
open FSharp.Control
open Newtonsoft.Json.Linq
open Pandacap.ActivityPub.Inbox.Interfaces
open Pandacap.ActivityPub.RemoteObjects.Interfaces
open Pandacap.ActivityPub.Services.Interfaces

exception ActivityHostMismatchxception
exception ActivityTemporarilyRejectedException

type CannotFetchObjectException(innerException: exn) =
    inherit exn("Cannot fetch the referenced ActivityPub object", innerException)

type internal ActorListSearchResult =
| Found
| NotFound
| ListIsEmpty
| CannotFetchEntireList

type internal UntrustedActivityPubInboxRequestHandler(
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

            let activityType = (Seq.exactlyOne expansionObj["@type"]).Value<string>()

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

            match activityType with
            | "https://www.w3.org/ns/activitystreams#Follow" ->
                if object.id = myActorId then
                    // We won't be added to their following collection until we send an Accept activity,
                    // and Follow activities are usually unresolvable, so let's just assume this is really them
                    // and add them to our followers list (which isn't public anyway).

                    let! claimedActor = fetchActorAsync claimedActorId
                    do! activityPubInboxActionHandler.RecordFollowAsync(activityId, claimedActor, cancellationToken)

            | "https://www.w3.org/ns/activitystreams#Undo" ->
                if object.types |> Seq.contains("https://www.w3.org/ns/activitystreams#Follow") then
                    do! activityPubInboxActionHandler.EraseFollowAsync(claimedActorId, cancellationToken)

                // Undos for other activities (Like, Announce, etc.) would only affect
                // non-public behavior of the application, and are ignored here.

            | "https://www.w3.org/ns/activitystreams#Accept"
            | "https://www.w3.org/ns/activitystreams#Reject" ->
                let requestAccepted = activityType.EndsWith("Accept")
                do! activityPubInboxActionHandler.MarkFollowerAsync(object.id, claimedActorId, requestAccepted, cancellationToken)

            | "https://www.w3.org/ns/activitystreams#Like"
            | "https://ns.mia.jetzt/as#Bite" ->
                // Record the activity type and add it to Notifications.
                if targetsMyContent object.id then
                    do! activityPubInboxActionHandler.RecordInteractionAsync(activityId, object.id, claimedActorId, activityType, cancellationToken)

            | "https://www.w3.org/ns/activitystreams#Announce" ->
                let! remoteAnnouncement = fetchAnnouncementAsync claimedActorId activityId
                let! claimedActor = fetchActorAsync claimedActorId

                for targetObjectId in remoteAnnouncement.ObjectIds do
                    do! activityPubInboxActionHandler.RecordAnnouncementAsync(claimedActor, activityId, targetObjectId, cancellationToken)// If it claims to be an Announce of one of our posts, add it to the Notifications section.

                    if targetsMyContent targetObjectId then
                        do! activityPubInboxActionHandler.RecordInteractionAsync(activityId, targetObjectId, claimedActorId, activityType, cancellationToken)

            | "https://www.w3.org/ns/activitystreams#Create" ->
                // Fetch the post itself from its original source, and then record it as appropriate.
                let! remotePost = fetchPostAsync claimedActorId object.id
                let! claimedActor = fetchActorAsync claimedActorId

                do! activityPubInboxActionHandler.RecordPostAsync(claimedActor, remotePost, cancellationToken)

            | "https://www.w3.org/ns/activitystreams#Update"
            | "https://www.w3.org/ns/activitystreams#Delete" ->
                if activityType = "https://www.w3.org/ns/activitystreams#Update" && object.id = claimedActorId then
                    let! claimedActor = activityPubRemoteActorService.FetchActorAsync(claimedActorId, cancellationToken)
                    do! activityPubInboxActionHandler.UpdateRemoteActorAsync(claimedActor, cancellationToken)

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
