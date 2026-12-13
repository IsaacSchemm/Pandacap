Imports System.Threading
Imports Newtonsoft.Json.Linq
Imports Pandacap.ActivityPub.RemoteObjects.Models

Public Interface IActivityPubRemoteAnnouncementService
    Function ParseExpandedObjectAsync(obj As JToken,
                                      cancellationToken As CancellationToken) As Task(Of RemoteAnnouncement)

    Function FetchAsync(url As String,
                        cancellationToken As CancellationToken) As Task(Of RemoteAnnouncement)
End Interface
