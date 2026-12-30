using System.Collections.Generic;
using System.Linq;
using Rhino;

namespace StoneMatcher
{
    public static class Inventory
    {
        /// <summary>Per-size stock: total in CSV, linked to scans, consumed by gems, still available.</summary>
        public static void Print(RhinoDoc doc, List<StoneEntry> entries)
        {
            RhinoApp.WriteLine($"{"Size",-22} {"Total",6} {"Scanned",8} {"Placed",7} {"Missing",8} {"Available",10}");
            var groups = entries.GroupBy(e => e.Shape + "|" + DocStore.F(e.Length) + "|" + DocStore.F(e.Width))
                                .OrderBy(g => g.First().Shape).ThenBy(g => g.First().Length).ThenBy(g => g.First().Width);
            foreach (var g in groups)
            {
                var f = g.First();
                int scanned = g.Count(e => e.Status == StoneStatus.Matched || e.Status == StoneStatus.Review || e.Status == StoneStatus.OutOfTolerance);
                int placed = g.Count(e => e.Status == StoneStatus.Placed);
                int missing = g.Count(e => e.Status == StoneStatus.Missing);
                int avail = g.Count(e => !e.IsAssigned);
                RhinoApp.WriteLine($"{Matcher.Size(f),-22} {g.Count(),6} {scanned,8} {placed,7} {missing,8} {avail,10}");
            }
            RhinoApp.WriteLine($"{"TOTAL",-22} {entries.Count,6} " +
                $"{entries.Count(e => e.Status == StoneStatus.Matched || e.Status == StoneStatus.Review || e.Status == StoneStatus.OutOfTolerance),8} " +
                $"{entries.Count(e => e.Status == StoneStatus.Placed),7} {entries.Count(e => e.Status == StoneStatus.Missing),8} {entries.Count(e => !e.IsAssigned),10}");

            var shortfall = doc.Strings.GetValue(DocStore.KeyShortfall);
            if (!string.IsNullOrEmpty(shortfall))
            {
                RhinoApp.WriteLine("Gems in the design with no stone available (last SM_SyncGems):");
                foreach (var line in shortfall.Split('\n').Where(l => l.Length > 0)) RhinoApp.WriteLine("  " + line);
            }
        }
    }
}
