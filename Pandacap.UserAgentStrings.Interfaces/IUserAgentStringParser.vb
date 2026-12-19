Imports Pandacap.UserAgentStrings.Models

Public Interface IUserAgentStringParser
    Function Parse(userAgentString As String) As UserAgent
End Interface
