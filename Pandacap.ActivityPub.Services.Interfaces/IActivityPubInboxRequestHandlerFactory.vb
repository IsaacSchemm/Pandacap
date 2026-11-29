Public Interface IActivityPubInboxRequestHandlerFactory
    Function PickHandlerAsync(httpSignatureValid As Boolean) As IActivityPubInboxRequestHandler
End Interface
