using Egocarib.AutoMapMarkers.Waypoints;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Egocarib.AutoMapMarkers.Utilities
{
    /// <summary>
    /// Recognises the game's replies to /waypoint add and remove commands. Built from translated reply
    /// templates, where each "{n}" placeholder matches any text and the rest must match exactly.
    /// </summary>
    public sealed class WaypointReplyMatcher
    {
        private static readonly Regex Placeholder = new Regex(@"\\\{\d+}");

        private readonly List<Regex> addReplyPatterns;
        private readonly List<Regex> removeReplyPatterns;

        public WaypointReplyMatcher(IEnumerable<string> addTemplates, IEnumerable<string> removeTemplates)
        {
            addReplyPatterns = ToPatterns(addTemplates);
            removeReplyPatterns = ToPatterns(removeTemplates);
        }

        /// <summary>True if the chat line is one of the game's replies to that kind of command.</summary>
        public bool IsReplyTo(WaypointCommandKind kind, string message)
        {
            List<Regex> patterns = kind == WaypointCommandKind.Add ? addReplyPatterns : removeReplyPatterns;
            return message != null && patterns.Any(pattern => pattern.IsMatch(message));
        }

        private static List<Regex> ToPatterns(IEnumerable<string> templates)
        {
            return templates
                .Where(template => !string.IsNullOrEmpty(template))
                .Select(template => new Regex("^" + Placeholder.Replace(Regex.Escape(template), ".*") + "$", RegexOptions.Singleline))
                .ToList();
        }
    }
}
