namespace Pandacap.ActivityPub.RemoteObjects.Models

type RemoteActor = {
    Type: string
    Id: string
    Inbox: string
    SharedInbox: string
    Outbox: string
    Following: string
    Followers: string
    PreferredUsername: string
    Name: string
    Summary: string
    Url: string
    IconUrl: string
    KeyId: string
    KeyPem: string
}
