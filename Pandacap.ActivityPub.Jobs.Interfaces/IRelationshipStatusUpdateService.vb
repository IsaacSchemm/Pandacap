Imports System.Threading

Public Interface IRelationshipStatusUpdateService
    Function UpdateAllAsync(cancellationToken As CancellationToken) As Task
End Interface
