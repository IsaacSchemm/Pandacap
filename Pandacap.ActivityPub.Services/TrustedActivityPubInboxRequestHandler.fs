namespace Pandacap.ActivityPub.Services

open System
open Newtonsoft.Json.Linq
open Pandacap.ActivityPub.Inbox.Interfaces
open Pandacap.ActivityPub.RemoteObjects.Interfaces
open Pandacap.ActivityPub.Services.Interfaces

type internal TrustedActivityPubInboxRequestHandler(
    activityPubRemoteActorService: IActivityPubRemoteActorService,
    activityPubRemotePostService: IActivityPubRemotePostService,
    activityPubInboxActionHandler: IActivityPubInboxActionHandler
) =
    interface IActivityPubInboxRequestHandler with
        member _.RateLimits = []

        member _.ProcessInboxMessageAsync(expansionObj, myActorId, cancellationToken) = task {
            // Expand the JSON-LD object and extract the ID of the actor field.

            let expandedActorObject = Seq.exactlyOne expansionObj["https://www.w3.org/ns/activitystreams#actor"]
            let actorId = (expandedActorObject["@id"]).Value<string>()

            // Fetch the actor from the remote server and ensure that the remote actor at that URL has a matching ID.

            let! actor = activityPubRemoteActorService.FetchActorAsync(actorId, cancellationToken)
            if actor.Id = actorId then
                // Determine the activity type.

                let activityId = (expansionObj["@id"]).Value<string>()
                let activityType = (Seq.exactlyOne expansionObj["@type"]).Value<string>()

                // Extract the subject(s) of the activity.

                let objects = expansionObj["https://www.w3.org/ns/activitystreams#object"]

                let getId (object: JToken) = object["@id"].Value<string>()
                let getTypes (object: JToken) = seq {
                    if not (isNull object["@type"]) then
                        for token in object["@type"] do
                            token.Value<string>()
                }

                match activityType with
                | "https://www.w3.org/ns/activitystreams#Follow" ->
                    // This is a request to follow the Pandacap user.
                    // It should have exactly one target, which should have the Pandacap user's actor ID.

                    let target = Seq.exactlyOne objects
                    let targetId = getId target

                    if targetId = myActorId then
                        do! activityPubInboxActionHandler.RecordFollowAsync(activityId, actor, cancellationToken)

                | "https://www.w3.org/ns/activitystreams#Undo" ->
                    for object in objects do
                        // Whatever activity this was, we want to undo it.

                        // Remove from the Shares section of the Inbox (in case this was an Announce)
                        do! activityPubInboxActionHandler.EraseAnnouncementAsync(getId object, actorId, cancellationToken)

                        // Remove from the Notifications section
                        do! activityPubInboxActionHandler.EraseInteractionAsync(getId object, actorId, cancellationToken)

                        // If this was a Follow, remove the user from the list of users who follow us
                        let types = set (seq {
                            if not (isNull object["@type"]) then
                                for token in object["@type"] do
                                    token.Value<string>()
                        })

                        if types.Contains("https://www.w3.org/ns/activitystreams#Follow") then
                            let source = Seq.exactlyOne object["https://www.w3.org/ns/activitystreams#actor"]
                            let target = Seq.exactlyOne object["https://www.w3.org/ns/activitystreams#object"]

                            let sourceId = getId source
                            let targetId = getId target

                            if sourceId = actorId && targetId = myActorId then
                                do! activityPubInboxActionHandler.EraseFollowAsync(actorId, cancellationToken)

                | "https://www.w3.org/ns/activitystreams#Accept" ->
                    for object in objects do
                        // Mark our following record for this user "accepted"
                        do! activityPubInboxActionHandler.MarkFollowerAsync(getId object, actorId, true, cancellationToken)

                | "https://www.w3.org/ns/activitystreams#Reject" ->
                    for object in objects do
                        // Mark our following record for this user "not accepted"
                        do! activityPubInboxActionHandler.MarkFollowerAsync(getId object, actorId, false, cancellationToken)

                | "https://www.w3.org/ns/activitystreams#Like"
                | "https://www.w3.org/ns/activitystreams#Dislike"
                | "https://www.w3.org/ns/activitystreams#Flag"
                | "https://www.w3.org/ns/activitystreams#Listen"
                | "https://www.w3.org/ns/activitystreams#Read"
                | "https://www.w3.org/ns/activitystreams#View"
                | "https://www.w3.org/ns/activitystreams#Announce"
                | "https://ns.mia.jetzt/as#Bite" ->
                    let tryParseUri str =
                        match Uri.TryCreate(str, UriKind.Absolute) with
                        | true, uri -> Some uri
                        | false, _ -> None

                    for targetObjectId in activityPubRemotePostService.GetAnnouncementSubjectIds(expansionObj) do
                        // For all of these activities: record the activity type and add it to Notifications
                        match tryParseUri targetObjectId, tryParseUri myActorId with
                        | (Some uri, Some me) when uri.Host = me.Host ->
                            do! activityPubInboxActionHandler.RecordInteractionAsync(activityId, targetObjectId, actorId, activityType, cancellationToken)
                        | _ -> ()

                        // If it was an Announce, add the post to the Shares section of the inbox
                        if activityType = "https://www.w3.org/ns/activitystreams#Announce" then
                            do! activityPubInboxActionHandler.RecordAnnouncementAsync(actor, activityId, targetObjectId, cancellationToken)

                | "https://www.w3.org/ns/activitystreams#Create" ->
                    for object in objects do
                        // Get the post from the activity itself and add it to the inbox
                        let! remotePost = activityPubRemotePostService.ParseExpandedObjectAsync(object, cancellationToken)
                        do! activityPubInboxActionHandler.RecordPostAsync(actor, remotePost, cancellationToken)

                | "https://www.w3.org/ns/activitystreams#Update" ->
                    for object in objects do
                        // If this update is to a Person object, update any matching follow and follower records
                        if getTypes object |> Seq.contains("https://www.w3.org/ns/activitystreams#Person") && getId object = actorId then
                            do! activityPubInboxActionHandler.UpdateRemoteActorAsync(actor, cancellationToken)

                        let! known = activityPubInboxActionHandler.IsPostKnownAsync(getId object, cancellationToken)
                        if known then
                            // If this update is to a post we have recorded somewhere, update that copy, if appropriate
                            let! remotePost = activityPubRemotePostService.ParseExpandedObjectAsync(object, cancellationToken)
                            do! activityPubInboxActionHandler.UpdatePostAsync(actor, remotePost, cancellationToken)

                | "https://www.w3.org/ns/activitystreams#Delete" ->
                    for object in objects do
                        let! known = activityPubInboxActionHandler.IsPostKnownAsync(getId object, cancellationToken)
                        if known then
                            // If this update is to a post we have recorded somewhere, delete it, if appropriate
                            do! activityPubInboxActionHandler.ErasePostAsync(actorId, getId object, cancellationToken)

                | _ -> ()

            ()
        }
