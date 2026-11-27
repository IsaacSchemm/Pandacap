namespace Pandacap.ActivityPub.RemoteObjects.Models

type RemoteOutboxItem =
| Create of target: string
| Announce of target: string
