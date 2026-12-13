namespace Pandacap.FurAffinity

open System
open System.Net
open System.Net.Http
open System.Threading
open FSharp.Data
open Pandacap.FurAffinity.Models
open Pandacap.FurAffinity.Interfaces

type internal FurAffinityOnlineStatsProvider(
    handlerProvider: IFurAffinityHttpHandlerProvider,
    timeProvider: TimeProvider
) =
    let flag = new SemaphoreSlim(1, 1)

    let mutable ok = false
    let mutable exp = DateTimeOffset.MinValue

    let isCloudflare403 (resp: HttpResponseMessage) =
        resp.StatusCode = HttpStatusCode.Forbidden
        && resp.Headers.Server |> Seq.exists (fun s -> s.Product.Name = "cloudflare")

    interface IFurAffinityOnlineStatsProvider with
        member _.IsBotUsageOkAsync(cancellationToken) = task {
            do! flag.WaitAsync(cancellationToken)

            try
                if exp < timeProvider.GetUtcNow() then
                    let httpMessageHandler = handlerProvider.GetOrCreateHandler()

                    use client = new HttpClient(httpMessageHandler, disposeHandler = false)

                    use! resp = client.GetAsync("https://www.furaffinity.net/help/", cancellationToken = cancellationToken)
                    if isCloudflare403 resp then
                        printfn "FurAffinity: Cloudflare active"
                    else
                        let! html = resp.EnsureSuccessStatusCode().Content.ReadAsStringAsync(cancellationToken)
                        let document = HtmlDocument.Parse html

                        let stats = Scraper.getOnlineStats document

                        ok <- stats.Registered < 15000
                        exp <-
                            if ok
                            then timeProvider.GetUtcNow().AddMinutes(5)
                            else timeProvider.GetUtcNow().AddMinutes(55)
            finally
                flag.Release() |> ignore

            return ok
        }
