namespace Pandacap.UserAgentStrings

open System.Text.RegularExpressions
open Pandacap.UserAgentStrings.Interfaces

type internal UserAgentStringParser() =
    let expressionMap = [
        (Regex "KHTML/[0-9.]+", true)
        (Regex "Trident/[0-9.]+", true)

        (Regex "compatible; (?<n>[^/,;\(\)]+)", false)

        (Regex "Chrome/[0-9.]+", true)
        (Regex "AppleWebKit/[0-9.]+", true)
        (Regex "rv:[0-9.]+.*Gecko", true)
    ]

    interface IUserAgentStringParser with
        member _.IsBrowser(userAgentString) = Seq.head (seq {
            if not (isNull userAgentString) then
                for (expression, result) in expressionMap do
                    if expression.IsMatch(userAgentString) then
                        result

            false
        })
