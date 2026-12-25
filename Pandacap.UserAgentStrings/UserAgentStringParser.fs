namespace Pandacap.UserAgentStrings

open System.Text.RegularExpressions
open Pandacap.UserAgentStrings.Interfaces

type internal UserAgentStringParser() =
    let expressionMap = [
        (Regex "KHTML/[0-9.]+", fun _ -> Engine KHTML)
        (Regex "Trident/[0-9.]+", fun _ -> Engine Trident)

        (Regex "compatible; (?<n>[^/,;\(\)]+)", fun str -> Other str)

        (Regex "Chrome/[0-9.]+", fun _ -> Engine Blink)
        (Regex "AppleWebKit/[0-9.]+", fun _ -> Engine WebKit)
        (Regex "rv:[0-9.]+.*Gecko", fun _ -> Engine Gecko)

        (Regex "^(?<n>[^/,;\(\)]+)", fun str -> Other str)
    ]

    let parse userAgentString = Seq.head (seq {
        for (expression, builder) in expressionMap do
            let m = expression.Match(userAgentString)
            if m.Success then
                builder (m.Groups["n"].Value.Trim())
    })

    interface IUserAgentStringParser with
        member _.IsBrowser(userAgentString) = (parse userAgentString).IsEngine
