namespace Pandacap.ActivityPub.RemoteObjects

open System
open System.Net
open System.Net.Http
open System.Threading
open System.Threading.Tasks
open FSharp.Control
open Newtonsoft.Json.Linq
open Pandacap.ActivityPub.JsonLd.Interfaces
open Pandacap.ActivityPub.RemoteObjects.Interfaces
open Pandacap.ActivityPub.RemoteObjects.Models
open Pandacap.ActivityPub.Services.Interfaces

type internal ActivityPubRemoteActorService(
    expansionService: IJsonLdExpansionService,
    requestHandler: IActivityPubRequestHandler
) =
    let mutable actorCache = Map.empty<string, RemoteActor>

    let fetchAsync (url: string) (cancellationToken: CancellationToken) = task {
        let uri = new Uri(url)
        let! json = requestHandler.GetJsonAsync(uri, cancellationToken)

        let object =
            json
            |> JObject.Parse
            |> expansionService.ExpandFirst

        return {
            Type = object
                |> node_type
                |> Seq.head
            Id =
                object
                |> node_id
            Inbox =
                object
                |> list "http://www.w3.org/ns/ldp#inbox"
                |> first node_id
            SharedInbox =
                object
                |> list "https://www.w3.org/ns/activitystreams#endpoints"
                |> combine "https://www.w3.org/ns/activitystreams#sharedInbox"
                |> first node_id
            Outbox =
                object
                |> list "https://www.w3.org/ns/activitystreams#outbox"
                |> first node_id
            Following =
                object
                |> list "https://www.w3.org/ns/activitystreams#following"
                |> first node_id
            Followers =
                object
                |> list "https://www.w3.org/ns/activitystreams#followers"
                |> first node_id
            PreferredUsername =
                object
                |> list "https://www.w3.org/ns/activitystreams#preferredUsername"
                |> first node_value
            Name =
                object
                |> list "https://www.w3.org/ns/activitystreams#name"
                |> first node_value
            Summary =
                object
                |> list "https://www.w3.org/ns/activitystreams#summary"
                |> first node_value
            Url =
                object
                |> list "https://www.w3.org/ns/activitystreams#url"
                |> first node_id
            IconUrl =
                object
                |> list "https://www.w3.org/ns/activitystreams#icon"
                |> combine "https://www.w3.org/ns/activitystreams#url"
                |> first node_id
            KeyId =
                object
                |> list "https://w3id.org/security#publicKey"
                |> first node_id
            KeyPem =
                object
                |> list "https://w3id.org/security#publicKey"
                |> combine "https://w3id.org/security#publicKeyPem"
                |> first node_value
        }
    }

    let rec is404 (exn: exn) =
        match exn with
        | :? HttpRequestException as ex when ex.StatusCode = Nullable HttpStatusCode.NotFound -> true
        | :? AggregateException as ex -> ex.InnerExceptions |> Seq.exists is404
        | ex -> not (isNull ex.InnerException) && is404 ex.InnerException

    let rec fetchListPage (url: string) = asyncSeq {
        let! cancellationToken = Async.CancellationToken

        try
            let uri = new Uri(url)
            let! json = requestHandler.GetJsonAsync(uri, cancellationToken) |> Async.AwaitTask

            let object =
                json
                |> JObject.Parse
                |> expansionService.ExpandFirst

            let firstPage =
                object
                |> list "https://www.w3.org/ns/activitystreams#first"
                |> first node_id

            if not (isNull firstPage) then
                yield! fetchListPage firstPage
            else
                // Both `items` and `orderedItems` expand to `https://www.w3.org/ns/activitystreams#items`, see:
                // https://github.com/w3c/activitystreams/blob/81e01ff00a758d118904f7d1d4eac84a37556ce2/ns/activitystreams.jsonld#L136

                let items =
                    object
                    |> list "https://www.w3.org/ns/activitystreams#items"
                    |> combine "@list"
                    //|> Seq.map node_id
                    |> Seq.toList

                yield! items

                let next =
                    object
                    |> list "https://www.w3.org/ns/activitystreams#next"
                    |> first node_id

                if items <> [] && not (isNull next) then
                    yield! fetchListPage next
        with ex when is404 ex -> ()
    }

    interface IActivityPubRemoteActorService with
        member _.FetchActorAsync(url: string, cancellationToken: CancellationToken) = task {
            match actorCache.TryFind(url) with
            | Some result -> return result
            | None ->
                let! actor = fetchAsync url cancellationToken
                actorCache <- actorCache |> Map.add url actor
                return actor
        }

        member this.FetchAddresseeAsync(url: string, cancellationToken: CancellationToken) = task {
            if url = PublicCollection.Id then
                return PublicCollection
            else
                try
                    let! actor = (this :> IActivityPubRemoteActorService).FetchActorAsync(url, cancellationToken)
                    match actor.Type with
                    | "https://www.w3.org/ns/activitystreams#Collection"
                    | "https://www.w3.org/ns/activitystreams#OrderedCollection" ->
                        return Collection url
                    | _ ->
                        return Actor actor
                with
                | :? HttpRequestException as ex when ex.StatusCode = Nullable HttpStatusCode.Unauthorized ->
                    return UnauthorizedObject url
                | _ ->
                    return InaccessibleObject url
        }

        member this.FetchAddresseesAsync(urls: string seq, cancellationToken: CancellationToken) =
            urls
            |> Seq.map (fun url -> (this :> IActivityPubRemoteActorService).FetchAddresseeAsync(url, cancellationToken))
            |> Task.WhenAll

        member _.FetchFollowersAsync(actor) = asyncSeq {
            if not (isNull actor.Followers) then
                for obj in fetchListPage actor.Followers do
                    node_id obj
        }

        member _.FetchFollowingAsync(actor) = asyncSeq {
            if not (isNull actor.Following) then
                for obj in fetchListPage actor.Following do
                    node_id obj
        }

        member _.FetchOutboxAsync(actor) = asyncSeq {
            if not (isNull actor.Outbox) then
                for obj in fetchListPage actor.Outbox do
                    let targets =
                        obj
                        |> list "https://www.w3.org/ns/activitystreams#object"
                        |> Seq.map node_id

                    for target in targets do
                        match node_type obj with
                        | ["https://www.w3.org/ns/activitystreams#Create"] -> Create target
                        | ["https://www.w3.org/ns/activitystreams#Announce"] -> Announce target
                        | _ -> ()
        }
