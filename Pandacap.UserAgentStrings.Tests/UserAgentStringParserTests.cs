using Pandacap.UserAgentStrings.Interfaces;
using Pandacap.UserAgentStrings.Models;

namespace Pandacap.UserAgentStrings.Tests
{
    [TestClass]
    public sealed class UserAgentStringParserTests
    {
        [TestMethod]
        [DynamicData(nameof(GetExpectedValues))]
        public void TestParse(string input, string name, string version, UserAgentCategory category)
        {
            IUserAgentStringParser parser = new UserAgentStringParser();

            var expected = new UserAgent(name, UserAgentVersion.Parse(version), category);

            Assert.AreEqual(
                expected,
                parser.Parse(input));
        }

        internal static IEnumerable<(string, string, string, UserAgentCategory)> GetExpectedValues()
        {
            yield return (
                "bluesky-firehose-labeler/1.0 (+aiohttp)",
                "bluesky-firehose-labeler",
                "1.0",
                UserAgentCategory.Social);

            yield return (
                "Bridgy Fed (https://fed.brid.gy/)",
                "Bridgy Fed",
                "0",
                UserAgentCategory.Social);

            yield return (
                "BskyAppView",
                "BskyAppView",
                "0",
                UserAgentCategory.Social);

            yield return (
                "facebookexternalua",
                "facebookexternalua",
                "0",
                UserAgentCategory.Other);

            yield return (
                "Mastodon/5.0.4 (http.rb/5.3.1; +https://mastodon.social/)",
                "Mastodon",
                "5.0.4",
                UserAgentCategory.Social);

            yield return (
                "Mozilla/5.0 (Android 17; Mobile; rv:162.0) Gecko/162.0 Firefox/162.0",
                "Firefox",
                "162.0",
                UserAgentCategory.Browser);

            yield return (
                "Mozilla/5.0 (compatible; AwarioBot/1.0; +https://awario.com/bots.html)",
                "AwarioBot",
                "1.0",
                UserAgentCategory.Other);

            yield return (
                "Mozilla/5.0 (compatible; Bytespider; spider-feedback@bytedance.com) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/70.0.0.0 Safari/537.36",
                "Bytespider",
                "0",
                UserAgentCategory.Other);

            yield return (
                "Mozilla/5.0 (Linux; Android 11; CPH2185) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/91.0.4472.101 Mobile Safari/537.36",
                "Chrome",
                "91.0.4472.101",
                UserAgentCategory.Browser);

            yield return (
                "Mozilla/5.0 (Linux; Android 6.0.1; Nexus 5X Build/MMB29P) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/158.0.8127.107 Mobile Safari/537.36 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)",
                "Googlebot",
                "2.1",
                UserAgentCategory.Browser);

            yield return (
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:162.0) Gecko/20100101 Firefox/162.0",
                "Firefox",
                "162.0",
                UserAgentCategory.Browser);

            yield return (
                "Mozilla/5.0 (Windows NT 10.0; WOW64; rv:128.0) Gecko/20100101 Firefox/128.0 SeaMonkey/2.53.21",
                "Firefox",
                "128.0",
                UserAgentCategory.Browser);

            yield return (
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/145.0.0.0 Safari/537.36",
                "Chrome",
                "145.0.0.0",
                UserAgentCategory.Browser);

            yield return (
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/159.0.0.0 Safari/537.36 Edg/159.0.0.0",
                "Edg",
                "159.0.0.0",
                UserAgentCategory.Browser);

            yield return (
                "Mozilla/5.0 AppleWebKit/537.36 (KHTML, like Gecko; compatible; Amazonbot/0.1; +https://developer.amazon.com/support/amazonbot) Chrome/119.0.6045.214 Safari/537.36",
                "Amazonbot",
                "0.1",
                UserAgentCategory.Other);

            yield return (
                "Mozilla/5.0 AppleWebKit/537.36 (KHTML, like Gecko; compatible; ClaudeBot/1.0; +claudebot@anthropic.com)",
                "ClaudeBot",
                "1.0",
                UserAgentCategory.Other);

            yield return (
                "Mozilla/5.0 AppleWebKit/537.36 (KHTML, like Gecko; compatible; KeenableBot/1.0; +https://keenable.ai/bot)",
                "KeenableBot",
                "1.0",
                UserAgentCategory.Other);

            yield return (
                "Mozilla/5.0 AppleWebKit/537.36 (KHTML, like Gecko); compatible; ShapBot/0.1.0",
                "ShapBot",
                "0.1.0",
                UserAgentCategory.Other);

            yield return (
                "Wafrn/2026.12.03-DEV (https://app.wafrn.net; +gabriel.amador.garcia@gmail.com) WafrnMediaCacher/2026.12.03-DEV",
                "Wafrn",
                "2026.12.03",
                UserAgentCategory.Other);

            yield return (
                "Mozilla/5.0 (Windows NT 6.3; WOW64; Trident/7.0; rv:11.0) like Gecko",
                "Trident",
                "7.0",
                UserAgentCategory.Browser);
        }
    }
}
