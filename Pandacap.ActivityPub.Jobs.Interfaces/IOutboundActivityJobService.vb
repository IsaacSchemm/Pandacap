Imports System.Threading

Public Interface IOutboundActivityJobService
    Function SendAllAsync(olderThan As DateTimeOffset,
                          cancellationToken As CancellationToken) As Task
End Interface
