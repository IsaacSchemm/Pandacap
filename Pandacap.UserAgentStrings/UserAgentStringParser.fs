namespace Pandacap.UserAgentStrings

open Pandacap.UserAgentStrings.Models
open Pandacap.UserAgentStrings.Interfaces
open System.Text.RegularExpressions

type internal UserAgentStringParser() =
    let expressionMap = [
        (Regex "(?<n>Edg)/(?<v>[0-9.]+)", Browser)
        (Regex "(?<n>Chrome)/(?<v>[0-9.]+)", Browser)
        (Regex "Version/(?<v>[0-9.]+) .*(?<n>Safari)", Browser)
        (Regex "(?<n>Firefox)/(?<v>[0-9.]+)", Browser)
        (Regex "(?<n>Trident)/(?<v>[0-9.]+)", Browser)

        (Regex "^(?<n>bluesky-firehose-labeler)/([0-9.]+)", Social)
        (Regex "^(?<n>Bridgy Fed)", Social)
        (Regex "^(?<n>BskyAppView)", Social)
        (Regex "^(?<n>Mastodon)/(?<v>[0-9.]+)", Social)
        (Regex "^(?<n>FlipboardProxy)/(?<v>[0-9.]+)", Social)
        (Regex "^(?<n>Wafrn)/(?<v>[0-9.]+)", Social)

        (Regex "compatible; (?<n>[^/]+)/(?<v>[0-9.]+)", Other)
        (Regex "^(?<n>[^/]+)/(?<v>[0-9.]+)", Other)
        (Regex "^(?<n>.*)$", Other)
    ]

    interface IUserAgentStringParser with
        member _.Parse(userAgentString) = Seq.head (seq {
            for (expression, category) in expressionMap do
                let m = expression.Match(userAgentString)
                if m.Success then {
                    name = m.Groups["n"].Value
                    version = UserAgentVersion.Parse(m.Groups["v"].Value)
                    category = category
                }

            {
                name = "Unknown"
                version = UserAgentVersion.Parse("")
                category = Other
            }
        })
