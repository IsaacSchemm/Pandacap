namespace Pandacap.UserAgentStrings.Models

open System

type UserAgentVersion = {
    components: int list
} with
    static member Parse(str: string) = {
        components =
            str.Split('.')
            |> Seq.map (fun substr ->
                match Int32.TryParse(substr) with
                | (true, v) -> v
                | (false, _) -> 0)
            |> Seq.toList
    }

    override this.ToString() =
        this.components
        |> Seq.map string
        |> String.concat "."
