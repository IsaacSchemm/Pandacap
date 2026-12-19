namespace Pandacap.UserAgentStrings.Models

type UserAgent = {
    name: string
    version: UserAgentVersion
    category: UserAgentCategory
} with
    override this.ToString() = String.concat " " (seq {
        this.name
        string this.version
    })
