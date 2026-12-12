namespace Pandacap.ActivityPub.Services

open System
open FSharp.Control
open Newtonsoft.Json.Linq
open Pandacap.ActivityPub.Inbox.Interfaces
open Pandacap.ActivityPub.RemoteObjects.Interfaces
open Pandacap.ActivityPub.Services.Interfaces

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

    let fetchPostAsync actorId objectId cancellationToken = task {
        try
            let! remotePost = activityPubRemotePostService.FetchPostAsync(objectId, cancellationToken)
            if remotePost.AttributedTo.Id <> actorId then
                failwith "AttributedTo does not match sender's actor ID"

            return remotePost
        with ex ->
            return raise (new CannotFetchObjectException(ex))
    }

    interface IActivityPubInboxRequestHandler with
        member _.ProcessInboxMessageAsync(expansionObj, myActorId, cancellationToken) = task {
            // Extract the ID of the actor field from the expanded JSON-LD object.

            let claimedActorId =
                let obj = Seq.exactlyOne expansionObj["https://www.w3.org/ns/activitystreams#actor"]
                (obj["@id"]).Value<string>()

            // Determine the activity type.

            let activityId = (expansionObj["@id"]).Value<string>()
            let activityType = (Seq.exactlyOne expansionObj["@type"]).Value<string>()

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

                    let! claimedActor = activityPubRemoteActorService.FetchActorAsync(claimedActorId, cancellationToken)
                    do! activityPubInboxActionHandler.RecordFollowAsync(activityId, claimedActor, cancellationToken)

            | "https://www.w3.org/ns/activitystreams#Undo" ->
                if object.types |> Seq.contains("https://www.w3.org/ns/activitystreams#Follow") then
                    let! known = activityPubInboxActionHandler.IsActorKnownAsync(object.id, cancellationToken)
                    if known then
                        // Enumerate all actors that the actor still follows.
                        // If we're still on the list, then don't remove the follower record.

                        let! claimedActor = activityPubRemoteActorService.FetchActorAsync(claimedActorId, cancellationToken)
                        let! result =
                            activityPubRemoteActorService.FetchFollowingAsync(claimedActor)
                            |> asyncSearchForActor myActorId

                        if result <> Found then
                            do! activityPubInboxActionHandler.EraseFollowAsync(claimedActorId, cancellationToken)

                // Undos for other activities (Like, Announce, etc.) would only affect
                // non-public behavior of the application, and are ignored here.

            | "https://www.w3.org/ns/activitystreams#Accept"
            | "https://www.w3.org/ns/activitystreams#Reject" ->
                // Check to see if we're on the remote actor's list of users who follow them.
                // If we are, mark our follow request as accepted; if not, mark it as not accepted.

                let! known = activityPubInboxActionHandler.IsActorKnownAsync(object.id, cancellationToken)
                if known then
                    let! claimedActor = activityPubRemoteActorService.FetchActorAsync(claimedActorId, cancellationToken)
                    let! result =
                        activityPubRemoteActorService.FetchFollowersAsync(claimedActor)
                        |> asyncSearchForActor myActorId

                    let requestAccepted =
                        match result with
                        | Found -> true
                        | NotFound -> false

                        // Guess based on the activity type (assume it's telling the truth)
                        | ListIsEmpty | CannotFetchEntireList -> activityType.EndsWith("Accept")

                    do! activityPubInboxActionHandler.MarkFollowerAsync(object.id, claimedActorId, requestAccepted, cancellationToken)

            | "https://www.w3.org/ns/activitystreams#Like"
            | "https://ns.mia.jetzt/as#Bite" ->
                // Record the activity type and add it to Notifications.
                if targetsMyContent object.id then
                    do! activityPubInboxActionHandler.RecordInteractionAsync(activityId, object.id, claimedActorId, activityType, cancellationToken)

            | "https://www.w3.org/ns/activitystreams#Announce" ->
                for targetObjectId in activityPubRemotePostService.GetAnnouncementSubjectIds(expansionObj) do
                    // If it claims to be an Announce of one of our posts, add it to the Notifications section.

                    if targetsMyContent targetObjectId then
                        do! activityPubInboxActionHandler.RecordInteractionAsync(activityId, targetObjectId, claimedActorId, activityType, cancellationToken)

                    // Before adding it to the inbox, look for a matching activity near the top of the actor's outbox.

                    try
                        let! claimedActor = activityPubRemoteActorService.FetchActorAsync(claimedActorId, cancellationToken)

                        let! existsInOutbox =
                            activityPubRemoteActorService.FetchOutboxAsync(claimedActor)
                            |> AsyncSeq.take 10
                            |> AsyncSeq.contains {
                                ActivityType = activityType
                                Target = targetObjectId
                            }

                        if existsInOutbox then
                            do! activityPubInboxActionHandler.RecordAnnouncementAsync(claimedActor, activityId, targetObjectId, cancellationToken)
                        else
                            failwith "Activity not found near top of actor's outbox"
                    with ex ->
                        Console.Error.WriteLine(ex)

                        // Take no other action on the activity; do not raise an error

            | "https://www.w3.org/ns/activitystreams#Create" ->
                // Fetch the post itself from its original source, and then record it as appropriate.
                let! remotePost = fetchPostAsync claimedActorId (object.id) cancellationToken
                let! claimedActor = activityPubRemoteActorService.FetchActorAsync(claimedActorId, cancellationToken)
                do! activityPubInboxActionHandler.RecordPostAsync(claimedActor, remotePost, cancellationToken)

            | "https://www.w3.org/ns/activitystreams#Update"
            | "https://www.w3.org/ns/activitystreams#Delete" ->
                if object.id = claimedActorId then
                    let! known = activityPubInboxActionHandler.IsActorKnownAsync(object.id, cancellationToken)
                    if known then
                        // If this update is to the actor, update any matching follow and follower records
                        let! claimedActor = activityPubRemoteActorService.FetchActorAsync(claimedActorId, cancellationToken)
                        do! activityPubInboxActionHandler.UpdateRemoteActorAsync(claimedActor, cancellationToken)
                else
                    let! known = activityPubInboxActionHandler.IsPostKnownAsync(object.id, cancellationToken)
                    if known then
                        try
                            // If this update is to a post we have recorded somewhere, fetch the new post and update that copy, if appropriate
                            let! remotePost = fetchPostAsync claimedActorId (object.id) cancellationToken
                            let! claimedActor = activityPubRemoteActorService.FetchActorAsync(claimedActorId, cancellationToken)
                            do! activityPubInboxActionHandler.UpdatePostAsync(claimedActor, remotePost, cancellationToken)
                        with :? CannotFetchObjectException ->
                            // If this update is to a post we have recorded somewhere, delete it, if appropriate.
                            do! activityPubInboxActionHandler.ErasePostAsync(claimedActorId, object.id, cancellationToken)

            | _ -> ()

            ()
        }
