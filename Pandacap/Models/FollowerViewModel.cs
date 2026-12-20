using Pandacap.UI.Elements;

namespace Pandacap.Models
{
    public class FollowerViewModel
    {
        public required IEnumerable<IFollower> Followers { get; set; }
        public required IEnumerable<string> ProblemInboxes { get; set; }
    }
}
