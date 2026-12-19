namespace Pandacap.UserAgentStrings

open Pandacap.UserAgentStrings.Interfaces

type UserAgent =
| Engine of Engine
| Other of string
with
    interface IUserAgent with
        member this.Name =
            match this with
            | Engine e -> $"{e}"
            | Other s -> s

        member this.IsBrowser =
            match this with
            | Engine _ -> true
            | _ -> false
