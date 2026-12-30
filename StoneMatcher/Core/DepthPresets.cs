using System;
using System.Collections.Generic;

namespace StoneMatcher
{
    /// <summary>
    /// Depth as a percentage of WIDTH (diameter for rounds), used only when the CSV has no depth.
    /// PLACEHOLDER VALUES - replace with your house standards.
    /// </summary>
    public static class DepthPresets
    {
        public static readonly Dictionary<string, double> Percent =
            new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
        {
            { "round",    70 },
            { "oval",     70 },
            { "pear",     65 },
            { "marquise", 65 },
            { "heart",    65 },
            { "cushion",  80 },
            { "emerald",  70 },
            { "asscher",  70 },
            { "radiant",  70 },
            { "princess", 80 },
            { "baguette", 65 },
            { "trapezoid",  65 },
            { "hexagon",  70 },
            { "octagon",  70 },
            { "triangle", 70 },
        };

        public const double FallbackPercent = 62;

        static readonly Dictionary<string, string> Aliases =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "rd", "round" }, { "rbc", "round" }, { "brilliant", "round" },
            { "ov", "oval" }, { "ps", "pear" }, { "pr", "pear" }, { "mq", "marquise" },
            { "ht", "heart" }, { "cu", "cushion" }, { "cush", "cushion" }, { "em", "emerald" },
            { "as", "asscher" }, { "rad", "radiant" }, { "pc", "princess" }, { "sq", "princess" },
            { "bg", "baguette" }, { "bag", "baguette" }, { "tb", "baguette" }, { "trap", "trapezoid" }, { "hex", "hexagon" }, { "oct", "octagon" },
            { "tri", "triangle" }, { "triangular", "triangle" },
        };

        public static string Normalize(string shape)
        {
            if (string.IsNullOrWhiteSpace(shape)) return "";
            var s = shape.Trim().ToLowerInvariant().Replace(" cut", "").Replace("-cut", "").Trim();
            return Aliases.TryGetValue(s, out var a) ? a : s;
        }

        public static double Get(string shape, out bool known)
        {
            known = Percent.TryGetValue(Normalize(shape), out var p);
            return known ? p : FallbackPercent;
        }
    }
}
