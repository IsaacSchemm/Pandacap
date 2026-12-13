namespace Pandacap.ActivityPub.RemoteObjects.Models

open System

type RemoteAnnouncement = {
    Id: string
    Actor: string
    AnnouncedAt: DateTimeOffset
    ObjectIds: string list
}
