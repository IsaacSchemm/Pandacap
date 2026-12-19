namespace Pandacap.UserAgentStrings.Tests

open Microsoft.VisualStudio.TestTools.UnitTesting
open Pandacap.UserAgentStrings
open Pandacap.UserAgentStrings.Interfaces

[<TestClass>]
type UserAgentStringParserTests() =
    static member GetExpectedValues() = seq {
        let social = [
            "bluesky-firehose-labeler", "bluesky-firehose-labeler/1.0 (+aiohttp)"
            "Bridgy Fed", "Bridgy Fed (https://fed.brid.gy/)"
            "BskyAppView", "BskyAppView"
            "Mastodon", "Mastodon/5.0.4 (http.rb/5.3.1; +https://mastodon.social/)"
            "Wafrn", "Wafrn/2026.12.03-DEV (https://app.wafrn.net; +gabriel.amador.garcia@gmail.com) WafrnMediaCacher/2026.12.03-DEV"
        ]

        let bots = [
            "facebookexternalua", "facebookexternalua"
            "AwarioBot", "Mozilla/5.0 (compatible; AwarioBot/1.0; +https://awario.com/bots.html)"
            "Bytespider", "Mozilla/5.0 (compatible; Bytespider; spider-feedback@bytedance.com) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/70.0.0.0 Safari/537.36"
            "Amazonbot", "Mozilla/5.0 AppleWebKit/537.36 (KHTML, like Gecko; compatible; Amazonbot/0.1; +https://developer.amazon.com/support/amazonbot) Chrome/119.0.6045.214 Safari/537.36"
            "ClaudeBot", "Mozilla/5.0 AppleWebKit/537.36 (KHTML, like Gecko; compatible; ClaudeBot/1.0; +claudebot@anthropic.com)"
            "KeenableBot", "Mozilla/5.0 AppleWebKit/537.36 (KHTML, like Gecko; compatible; KeenableBot/1.0; +https://keenable.ai/bot)"
            "ShapBot", "Mozilla/5.0 AppleWebKit/537.36 (KHTML, like Gecko); compatible; ShapBot/0.1.0"
            "Googlebot", "Mozilla/5.0 (Linux; Android 6.0.1; Nexus 5X Build/MMB29P) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/158.0.8127.107 Mobile Safari/537.36 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)"
        ]

        let browsers = [
            Gecko, "Mozilla/5.0 (Android 17; Mobile; rv:162.0) Gecko/162.0 Firefox/162.0"
            Gecko, "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:162.0) Gecko/20100101 Firefox/162.0"
            Gecko, "Mozilla/5.0 (Windows NT 10.0; WOW64; rv:128.0) Gecko/20100101 Firefox/128.0 SeaMonkey/2.53.21"

            Blink, "Mozilla/5.0 (Linux; Android 11; CPH2185) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/91.0.4472.101 Mobile Safari/537.36"
            Blink, "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/145.0.0.0 Safari/537.36"
            Blink, "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/159.0.0.0 Safari/537.36 Edg/159.0.0.0"

            WebKit, "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/16.0 Safari/605.1.15"
            WebKit, "Mozilla/5.0 (iPhone; CPU iPhone OS 18_7_12 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/27.0 Mobile/15E148 Safari/604.1"

            KHTML, "Mozilla/5.0 (X11; Linux) KHTML/4.9.1 (like Gecko) Konqueror/4.9"
            KHTML, "Mozilla/5.0 (compatible; Konqueror/4.2; Linux; X11; x86_64) KHTML/4.2.4 (like Gecko) Fedora/4.2.4-2.fc11"

            Trident, "Mozilla/4.0 (compatible; MSIE 8.0; Windows NT 5.1; Trident/4.0)"
            Trident, "Mozilla/5.0 (Windows NT 10.0; Trident/7.0; rv:11.0) like Gecko"
        ]

        for name, ua in social do yield name, false, ua
        for name, ua in bots do yield name, false, ua
        for engine, ua in browsers do yield $"{engine}", true, ua
    }

    [<TestMethod>]
    [<DynamicData("GetExpectedValues")>]
    member _.TestParse(name: string, isBrowser: bool, ua: string) =
        let parser: IUserAgentStringParser = new UserAgentStringParser()
        let result = parser.Parse(ua)

        Assert.AreEqual(name, result.Name)
        Assert.AreEqual(isBrowser, result.IsBrowser)
