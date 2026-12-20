Imports Pandacap.UI.Elements

Public Interface IBlueskyFollowerService
    Function GetFollowersAsync(did As String) As IAsyncEnumerable(Of IFollower)
End Interface
