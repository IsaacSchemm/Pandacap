Imports System.Threading
Imports Microsoft.FSharp.Collections
Imports Newtonsoft.Json.Linq

Public Interface IActivityPubInboxRequestHandler
    ReadOnly Property RateLimits As FSharpList(Of (Current As Integer, Maximum As Integer))

    Function ProcessInboxMessageAsync(expandedObject As JToken,
                                      myActorId As String,
                                      cancellationToken As CancellationToken) As Task
End Interface
