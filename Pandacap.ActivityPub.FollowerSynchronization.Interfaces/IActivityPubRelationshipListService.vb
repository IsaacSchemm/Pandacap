Imports System.Threading

Public Interface IActivityPubRelationshipListService
    Function SearchRemoteFollowersAsync(remoteActorId As String,
                                        searchForActorId As String,
                                        cancellationToken As CancellationToken) As Task(Of RelationshipListCheckResult)

    Function SearchRemoteFollowingAsync(remoteActorId As String,
                                        searchForActorId As String,
                                        cancellationToken As CancellationToken) As Task(Of RelationshipListCheckResult)
End Interface
