namespace Pandacap.ActivityPub.RemoteObjects

open System
open Newtonsoft.Json.Linq
open Pandacap.ActivityPub.JsonLd.Interfaces
open Pandacap.ActivityPub.RemoteObjects.Interfaces
open Pandacap.ActivityPub.RemoteObjects.Models
open Pandacap.ActivityPub.Services.Interfaces

type internal ActivityPubRemoteAnnouncementService(
    expansionService: IJsonLdExpansionService,
    requestHandler: IActivityPubRequestHandler
) =
    let getAnnouncementSubjectIds(expandedAnnounceObject: JToken) = [
        for innerObject in expandedAnnounceObject |> list "https://www.w3.org/ns/activitystreams#object" do
            if node_type innerObject |> Seq.contains "https://www.w3.org/ns/activitystreams#Create" then
                for obj in innerObject |> list "https://www.w3.org/ns/activitystreams#object" do
                    node_id obj
            else
                node_id innerObject
    ]

    let parse (object: JToken) = {
        Id =
            node_id object
        Actor =
            object
            |> list "https://www.w3.org/ns/activitystreams#actor"
            |> List.map node_id
            |> List.head
        AnnouncedAt =
            object
            |> list "https://www.w3.org/ns/activitystreams#published"
            |> List.map (fun token -> token["@value"].Value<DateTime>())
            |> List.map DateTimeOffset
            |> List.tryHead
            |> Option.defaultValue DateTimeOffset.UtcNow
        ObjectIds = [
            for innerObject in object |> list "https://www.w3.org/ns/activitystreams#object" do
                if node_type innerObject |> Seq.contains "https://www.w3.org/ns/activitystreams#Create" then
                    for obj in innerObject |> list "https://www.w3.org/ns/activitystreams#object" do
                        node_id obj
                else
                    node_id innerObject
        ]
    }

    interface IActivityPubRemoteAnnouncementService with
        member _.FetchAsync(url, cancellationToken) = task {
            let uri = new Uri(url)
            let! json = requestHandler.GetJsonAsync(uri, cancellationToken)
            let object = json |> JObject.Parse |> expansionService.ExpandFirst
            return parse object
        }

        member _.ParseExpandedObjectAsync(object, _) = task {
            return parse object
        }
