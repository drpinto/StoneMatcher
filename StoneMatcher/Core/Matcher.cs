using System;
using System.Collections.Generic;
using System.Linq;

namespace StoneMatcher
{
    /// <summary>
    /// One-to-one assignment of scans to unassigned CSV entries.
    /// A pair is a candidate when every checked dimension is within tolerance.
    /// Uses augmenting paths (max-cardinality bipartite matching) with candidates tried
    /// in order of lowest error, so one scan never "steals" the only entry another scan could use.
    /// </summary>
    public static class Matcher
    {
        public static bool Within(StoneEntry e, double l, double w, double d, double tol, bool checkEstDepth, out double err)
        {
            double dl = Math.Abs(e.Length - l), dw = Math.Abs(e.Width - w);
            double dd = (!e.DepthEstimated || checkEstDepth) ? Math.Abs(e.Depth - d) : 0;
            err = Math.Sqrt(dl * dl + dw * dw + dd * dd);
            const double eps = 1e-9;
            return dl <= tol + eps && dw <= tol + eps && dd <= tol + eps;
        }

        public static void Run(List<StoneEntry> entries, List<ScanItem> scans, double tol, bool checkEstDepth)
        {
            int n = scans.Count;
            var cand = new List<(int e, double err)>[n];
            for (int s = 0; s < n; s++)
            {
                cand[s] = new List<(int, double)>();
                for (int e = 0; e < entries.Count; e++)
                {
                    if (entries[e].IsAssigned) continue;
                    if (Within(entries[e], scans[s].L, scans[s].W, scans[s].D, tol, checkEstDepth, out double err))
                        cand[s].Add((e, err));
                }
                cand[s].Sort((a, b) => a.err.CompareTo(b.err));
            }

            var owner = Enumerable.Repeat(-1, entries.Count).ToArray();
            var match = Enumerable.Repeat(-1, n).ToArray();
            foreach (int s in Enumerable.Range(0, n).OrderBy(i => cand[i].Count))
                if (cand[s].Count > 0) Augment(s, cand, owner, match, new bool[entries.Count]);

            for (int s = 0; s < n; s++)
            {
                var sc = scans[s]; sc.Entry = match[s];
                if (sc.Entry >= 0)
                {
                    var me = entries[sc.Entry];
                    var others = cand[s].Where(c => !entries[c.e].SameSizeAs(me))
                                        .Select(c => entries[c.e].Id).Distinct().ToList();
                    int same = cand[s].Count(c => entries[c.e].SameSizeAs(me));
                    var notes = new List<string>();
                    if (others.Count > 0)
                    {
                        sc.Review = true;
                        notes.Add($"Other sizes within tolerance: {string.Join(", ", others.Take(4))}{(others.Count > 4 ? "..." : "")}");
                    }
                    if (same > 1) notes.Add($"Interchangeable with {same - 1} identical CSV entr{(same - 1 == 1 ? "y" : "ies")}");
                    if (!sc.TableFound) notes.Add("Table not detected - check orientation");
                    sc.Note = string.Join("; ", notes);
                }
                else
                {
                    var free = Enumerable.Range(0, entries.Count).Where(e => !entries[e].IsAssigned && owner[e] < 0).ToList();
                    if (cand[s].Count > 0)
                        sc.Note = "All in-tolerance entries were used by other scans (more scans than CSV entries of this size)";
                    else if (free.Count == 0)
                        sc.Note = "No unassigned CSV entries left";
                    else
                    {
                        int best = free.OrderBy(e => Dist(entries[e], sc)).First();
                        var b = entries[best];
                        sc.Note = $"Nearest: {b.Id} ({b.Length:0.00}x{b.Width:0.00}x{b.Depth:0.00}) " +
                                  $"dL {sc.L - b.Length:+0.00;-0.00} dW {sc.W - b.Width:+0.00;-0.00} dD {sc.D - b.Depth:+0.00;-0.00}" +
                                  (b.DepthEstimated ? " (depth est.)" : "");
                    }
                }
            }
        }

        static bool Augment(int s, List<(int e, double err)>[] cand, int[] owner, int[] match, bool[] seen)
        {
            foreach (var c in cand[s])
            {
                if (seen[c.e]) continue;
                seen[c.e] = true;
                if (owner[c.e] < 0 || Augment(owner[c.e], cand, owner, match, seen))
                {
                    owner[c.e] = s; match[s] = c.e; return true;
                }
            }
            return false;
        }

        // ------------------------------------------------------------------ MatrixGold gems (melee)
        static readonly HashSet<string> RoundFamily = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "round", "oval" };
        static readonly HashSet<string> SquareFamily = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "princess", "asscher", "radiant", "emerald", "baguette" };

        /// <summary>Outline-fill heuristic so a 1.5 mm princess gem never consumes a 1.5 mm round. Unknown shapes always pass.</summary>
        public static bool ShapeCompatible(string shape, double fill)
        {
            if (fill <= 0) return true;
            if (RoundFamily.Contains(shape)) return fill < 0.86;
            if (SquareFamily.Contains(shape)) return fill >= 0.86;
            return true;
        }

        /// <summary>
        /// Each gem consumes one free CSV entry of the closest size within tolerance (length + width; depth ignored,
        /// because the gem's depth comes from the CAD gem library, not the real stone).
        /// </summary>
        public static void AllocateGems(List<StoneEntry> entries, List<ScanItem> gems, double tol, bool shapeCheck)
        {
            var reps = new List<StoneEntry>(); var stock = new List<Stack<int>>();
            for (int e = entries.Count - 1; e >= 0; e--)
            {
                if (entries[e].IsAssigned) continue;
                int b = reps.FindIndex(r => r.SameSizeAs(entries[e]));
                if (b < 0) { reps.Add(entries[e]); stock.Add(new Stack<int>()); b = reps.Count - 1; }
                stock[b].Push(e);
            }

            var cands = new List<int>[gems.Count];
            for (int g = 0; g < gems.Count; g++)
            {
                var gm = gems[g];
                cands[g] = Enumerable.Range(0, reps.Count)
                    .Where(b => Math.Abs(reps[b].Length - gm.L) <= tol + 1e-9 && Math.Abs(reps[b].Width - gm.W) <= tol + 1e-9 &&
                                (!shapeCheck || ShapeCompatible(reps[b].Shape, gm.Fill)))
                    .OrderBy(b => Math.Abs(reps[b].Length - gm.L) + Math.Abs(reps[b].Width - gm.W)).ToList();
            }

            foreach (int g in Enumerable.Range(0, gems.Count).OrderBy(i => cands[i].Count))
            {
                var gm = gems[g];
                int b = -1;
                foreach (var x in cands[g]) if (stock[x].Count > 0) { b = x; break; }
                if (b >= 0) { gm.Entry = stock[b].Pop(); gm.Note = ""; continue; }

                if (cands[g].Count > 0)
                    gm.Note = $"Out of stock: {Size(reps[cands[g][0]])}";
                else
                {
                    var near = reps.OrderBy(r => Math.Max(Math.Abs(r.Length - gm.L), Math.Abs(r.Width - gm.W))).FirstOrDefault();
                    gm.Note = near == null ? "No CSV sizes available"
                        : $"No CSV size within {tol:0.###} mm. Nearest {Size(near)} (dL {gm.L - near.Length:+0.00;-0.00}, dW {gm.W - near.Width:+0.00;-0.00})";
                }
            }
        }

        public static string Size(StoneEntry e) =>
            Math.Abs(e.Length - e.Width) < 1e-6 ? $"{e.Shape} {e.Length:0.00}" : $"{e.Shape} {e.Length:0.00}x{e.Width:0.00}";

        static double Dist(StoneEntry e, ScanItem s) =>
            Math.Max(Math.Abs(e.Length - s.L), Math.Abs(e.Width - s.W));
    }
}
