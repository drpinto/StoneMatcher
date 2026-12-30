using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace StoneMatcher
{
    /// <summary>
    /// Reads a stone list. Header row is optional.
    ///  With header : columns found by name (ID, Shape, Length, Width, Depth, Qty - any order, extras ignored).
    ///  No header   : ID, Shape, Length, Width, Depth
    /// Width blank -> Width = Length (rounds). Depth blank/0 -> shape preset.
    /// </summary>
    public static class CsvLoader
    {
        static readonly string[] IdNames     = { "id", "stoneid", "stone", "sku", "item", "name", "lot" };
        static readonly string[] ShapeNames  = { "shape", "cut" };
        static readonly string[] LengthNames = { "length", "len", "l", "diameter", "dia", "size" };
        static readonly string[] WidthNames  = { "width", "w" };
        static readonly string[] DepthNames  = { "depth", "d", "height", "h" };
        static readonly string[] QtyNames    = { "qty", "quantity", "count", "pcs" };

        public static List<StoneEntry> Load(string path, IEnumerable<string> existingIds, List<string> warnings)
        {
            var rows = File.ReadAllLines(path)
                           .Where(l => !string.IsNullOrWhiteSpace(l))
                           .Select(Split).ToList();
            var result = new List<StoneEntry>();
            if (rows.Count == 0) { warnings.Add("CSV is empty."); return result; }

            int iId = 0, iShape = 1, iL = 2, iW = 3, iD = 4, iQty = -1;
            int start = 0;
            var head = rows[0].Select(NormHeader).ToArray();
            if (head.Any(h => LengthNames.Contains(h) || ShapeNames.Contains(h) || IdNames.Contains(h)))
            {
                iId = Find(head, IdNames); iShape = Find(head, ShapeNames); iL = Find(head, LengthNames);
                iW = Find(head, WidthNames); iD = Find(head, DepthNames); iQty = Find(head, QtyNames);
                start = 1;
                if (iL < 0) { warnings.Add("No Length column found in header."); return result; }
            }

            var used = new HashSet<string>(existingIds ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            for (int r = start; r < rows.Count; r++)
            {
                var c = rows[r];
                int line = r + 1;
                if (!TryNum(Cell(c, iL), out double L) || L <= 0) { warnings.Add($"Line {line}: invalid length - skipped."); continue; }
                double W = TryNum(Cell(c, iW), out double w) && w > 0 ? w : L;
                if (W > L) { var t = L; L = W; W = t; }

                string shape = DepthPresets.Normalize(Cell(c, iShape));
                bool est = false;
                if (!TryNum(Cell(c, iD), out double D) || D <= 0)
                {
                    double pct = DepthPresets.Get(shape, out bool known);
                    if (!known) warnings.Add($"Line {line}: shape '{shape}' has no depth preset - used {pct}%.");
                    D = Math.Round(W * pct / 100.0, 3);
                    est = true;
                }

                int qty = TryNum(Cell(c, iQty), out double q) && q >= 1 ? (int)Math.Round(q) : 1;
                string baseId = Cell(c, iId);
                if (string.IsNullOrWhiteSpace(baseId)) baseId = "S" + line.ToString("000");

                for (int k = 1; k <= qty; k++)
                {
                    string id = qty > 1 ? $"{baseId}-{k}" : baseId;
                    string unique = id; int n = 2;
                    while (used.Contains(unique)) unique = $"{id}#{n++}";
                    if (unique != id) warnings.Add($"Line {line}: duplicate ID '{id}' renamed '{unique}'.");
                    used.Add(unique);
                    result.Add(new StoneEntry { Id = unique, Shape = shape, Length = L, Width = W, Depth = D, DepthEstimated = est });
                }
            }
            return result;
        }

        static string NormHeader(string h)
        {
            var s = new string((h ?? "").ToLowerInvariant().Where(char.IsLetter).ToArray());
            if (s.Length > 2 && s.EndsWith("mm")) s = s.Substring(0, s.Length - 2);
            return s;
        }

        static int Find(string[] head, string[] names)
        {
            foreach (var n in names) { int i = Array.IndexOf(head, n); if (i >= 0) return i; }
            return -1;
        }

        static string Cell(string[] c, int i) => i >= 0 && i < c.Length ? c[i].Trim() : "";

        static bool TryNum(string s, out double v)
        {
            s = (s ?? "").ToLowerInvariant().Replace("mm", "").Trim();
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }

        static string[] Split(string line)
        {
            var cells = new List<string>(); var sb = new StringBuilder(); bool q = false;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (ch == '"') { if (q && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; } else q = !q; }
                else if (ch == ',' && !q) { cells.Add(sb.ToString()); sb.Clear(); }
                else sb.Append(ch);
            }
            cells.Add(sb.ToString());
            return cells.ToArray();
        }
    }
}
