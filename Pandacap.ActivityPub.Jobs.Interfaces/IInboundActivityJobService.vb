Imports System.Threading

Public Interface IInboundActivityJobService
    Function ProcessAllAsync(olderThan As DateTimeOffset,
                             cancellationToken As CancellationToken) As Task
End Interface
