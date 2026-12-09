using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Egocarib.AutoMapMarkers.Waypoints
{
    /// <summary>
    /// Waypoint title, duplicate and nearest-marker rules shared by the server path
    /// (<see cref="Utilities.WaypointUtil"/>) and the client command path. Pure: no game API access.
    /// </summary>
    public static class WaypointRules
    {
        private static readonly Regex CoordinateSuffix =
            new Regex(@"^(?<MarkerTitle>.+?) +\[\-?\d+, \-?\d+, \-?\d+\]$", RegexOptions.Compiled);

        /// <summary>
        /// Combines a marker title with an optional dynamic component, deduplicating
        /// any shared prefix and unwrapping redundant parentheses.
        /// e.g. "Lupine" + "Lupine (Blue)" → "Lupine (Blue)"
        ///      "Traders" + "Agriculture trader" → "Traders (Agriculture trader)"
        ///      "Wild crops" + "Flax" → "Wild crops (Flax)"
        /// </summary>
        public static string FormatDynamicTitle(string markerTitle, string dynamicComponent)
        {
            if (string.IsNullOrEmpty(dynamicComponent))
                return markerTitle;

            // Strip the marker title from the front of the dynamic component (case-insensitive)
            string trimmed = dynamicComponent;
            if (trimmed.StartsWith(markerTitle, StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(markerTitle.Length).TrimStart();
            }

            // Unwrap outer parentheses if present, e.g. "(Blue)" → "Blue"
            if (trimmed.Length >= 2 && trimmed[0] == '(' && trimmed[trimmed.Length - 1] == ')')
            {
                trimmed = trimmed.Substring(1, trimmed.Length - 2).Trim();
            }

            if (string.IsNullOrEmpty(trimmed))
                return markerTitle;

            return $"{markerTitle} ({trimmed})";
        }

        /// <summary>
        /// Compares two waypoint titles, ignoring a "  [X, Y, Z]" coordinate suffix the mod may have appended.
        /// The suffix may be preceded by one or more spaces: titles sent as /waypoint commands are stored
        /// by the server with whitespace collapsed to single spaces.
        /// </summary>
        public static bool MatchingWaypointTitle(string title1, string title2)
        {
            if (string.IsNullOrEmpty(title1) || string.IsNullOrEmpty(title2))
                return title1 == title2;

            if (title1.Last() == ']' && title2.Last() == ']')
            {
                var match1 = CoordinateSuffix.Match(title1);
                var match2 = CoordinateSuffix.Match(title2);
                if (match1.Success && match2.Success)
                    return match1.Groups["MarkerTitle"].Value == match2.Groups["MarkerTitle"].Value;
            }
            return title1 == title2;
        }

        /// <summary>
        /// Builds the final waypoint title. When <paramref name="coordinateOrigin"/> is given, appends
        /// "  [x, y, z]" with x/z relative to that origin (the world's default spawn).
        /// </summary>
        public static string BuildTitle(string markerTitle, string dynamicComponent, Vec3d position, BlockPos coordinateOrigin)
        {
            string title = FormatDynamicTitle(markerTitle, dynamicComponent);
            if (coordinateOrigin == null)
                return title;

            Vec3d playerFriendlyPos = position.Clone().Sub(coordinateOrigin);
            return string.Create(CultureInfo.InvariantCulture, $"{title}  [{playerFriendlyPos.XInt}, {position.YInt}, {playerFriendlyPos.ZInt}]");
        }

        /// <summary>
        /// True if an existing waypoint already marks this spot: within the coverage radius on X/Z,
        /// with a matching title and icon, and the same color (unless <paramref name="color"/> is null).
        /// </summary>
        public static bool IsCovered(IEnumerable<Waypoint> existing, Vec3d position, string title, string icon, int? color, int coverageRadius)
        {
            foreach (Waypoint waypoint in existing)
            {
                if (waypoint?.Position == null)
                    continue;

                double xDiff = Math.Abs(waypoint.Position.X - position.X);
                double zDiff = Math.Abs(waypoint.Position.Z - position.Z);
                if (Math.Max(xDiff, zDiff) >= coverageRadius)
                    continue;

                if (MatchingWaypointTitle(waypoint.Title, title)
                    && waypoint.Icon == icon
                    && (color == null || waypoint.Color == color))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Index of the waypoint nearest to <paramref name="searchPosition"/> whose title contains
        /// <paramref name="titlePattern"/> (any title when null) and that lies within <paramref name="maxRadius"/>;
        /// -1 if there is none.
        /// </summary>
        public static int FindNearestIndex(IReadOnlyList<Waypoint> waypoints, Vec3d searchPosition, string titlePattern, double maxRadius)
        {
            int nearestIndex = -1;
            double nearestDistance = double.MaxValue;

            for (int i = 0; i < waypoints.Count; i++)
            {
                Waypoint wp = waypoints[i];
                if (wp?.Position == null)
                    continue;
                if (titlePattern != null && (wp.Title == null || !wp.Title.Contains(titlePattern)))
                    continue;

                double distance = searchPosition.DistanceTo(wp.Position);
                if (distance > maxRadius)
                    continue;

                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearestIndex = i;
                }
            }
            return nearestIndex;
        }
    }
}
