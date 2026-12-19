namespace Pandacap.UserAgentStrings

open System.Runtime.CompilerServices
open Microsoft.Extensions.DependencyInjection
open Pandacap.UserAgentStrings.Interfaces

[<Extension>]
module DependencyInjectionExtensions =
    [<Extension>]
    let AddUserAgentStringParser(serviceCollection: IServiceCollection) =
        serviceCollection
            .AddScoped<IUserAgentStringParser, UserAgentStringParser>()
