Imports System.Threading
Imports Pandacap.ActivityPub.RemoteObjects.Models

Public Interface IActivityPubRemoteActorService
    Function FetchActorAsync(url As String,
                             cancellationToken As CancellationToken) As Task(Of RemoteActor)

    Function FetchAddresseeAsync(url As String,
                                 cancellationToken As CancellationToken) As Task(Of RemoteAddressee)

    Function FetchAddresseesAsync(urls As IEnumerable(Of String),
                                  cancellationToken As CancellationToken) As Task(Of RemoteAddressee())

    Function FetchFollowersAsync(actor As RemoteActor) As IAsyncEnumerable(Of String)

    Function FetchFollowingAsync(actor As RemoteActor) As IAsyncEnumerable(Of String)

    Function FetchOutboxAsync(actor As RemoteActor) As IAsyncEnumerable(Of RemoteOutboxActivity)
End Interface
