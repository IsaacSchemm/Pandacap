namespace Pandacap.ActivityPub.Models

open Microsoft.FSharp.Reflection

type InboundContentActivity = Create | Update
type InboundGeneralActivity = Follow | Undo | Accept | Reject | Like | Bite

[<RequireQualifiedAccess>]
type InboundActivityTypeCategory = Announce | Content | Delete | General
with
    member this.Quota =
        match this with
        | InboundActivityTypeCategory.Announce -> 100
        | InboundActivityTypeCategory.Delete -> 200
        | InboundActivityTypeCategory.Content -> 100
        | InboundActivityTypeCategory.General -> 50

type InboundActivityType =
| Announce
| Create | Update
| Delete
| Follow | Undo | Accept | Reject | Like | Bite
with
    member this.Category =
        match this with
        | Announce -> InboundActivityTypeCategory.Announce
        | Create | Update -> InboundActivityTypeCategory.Content
        | Delete -> InboundActivityTypeCategory.Delete
        | Follow | Undo | Accept | Reject | Like | Bite -> InboundActivityTypeCategory.General

    member this.Id =
        match this with
        | Bite -> "https://ns.mia.jetzt/as#Bite"
        | x ->
            let name = match FSharpValue.GetUnionFields(x, x.GetType()) with case, _ -> case.Name
            $"https://www.w3.org/ns/activitystreams#{name}"

module InboundActivityType =
    let all = [
        Follow
        Undo
        Accept
        Reject
        Like
        Bite
        Create
        Update
        Delete
    ]

    let tryParse id =
        all
        |> Seq.where (fun x -> x.Id = id)
        |> Seq.tryHead

    let tryParseAll ids =
        ids
        |> Seq.choose tryParse
