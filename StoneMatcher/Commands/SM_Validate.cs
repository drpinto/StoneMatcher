using System;
using System.Collections.Generic;
using System.Linq;
using Rhino;
using Rhino.Commands;
using Rhino.Input;
using Rhino.Input.Custom;

namespace StoneMatcher
{
    /// <summary>QA pass after reopening a file: re-measures every linked stone and checks the links are intact.</summary>
    [System.Runtime.InteropServices.Guid("74a50266-f72b-4549-ab40-32aefbf3aea8")]
    public class SM_Validate : Command
    {
        public override string EnglishName => "SM_Validate";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            var entries = DocStore.Load(doc);
            if (entries.Count == 0) { RhinoApp.WriteLine("No stone list in this document."); return Result.Nothing; }

            var tol = new OptionDouble(DocStore.GetTolerance(doc), 0.001, 10);
            var estDepth = new OptionToggle(false, "Ignore", "Check");
            var selectProblems = new OptionToggle(true, "No", "Yes");
            var gg = new GetOption();
            gg.SetCommandPrompt("Validate stone links. Press Enter to run");
            gg.AcceptNothing(true);
            while (true)
            {
                gg.ClearCommandOptions();
                gg.AddOptionDouble("ToleranceMM", ref tol);
                gg.AddOptionToggle("EstimatedDepth", ref estDepth);
                gg.AddOptionToggle("SelectProblems", ref selectProblems);
                var r = gg.Get();
                if (r == GetResult.Option) continue;
                if (r == GetResult.Nothing) break;
                return Result.Cancel;
            }

            double toMm = DocStore.ToMm(doc);
            var problems = new List<Guid>();
            int ok = 0, review = 0, missing = 0, oot = 0, retagged = 0;
            var lM = DocStore.MatchedLayer(doc); var lR = DocStore.ReviewLayer(doc);

            foreach (var e in entries.Where(x => x.IsAssigned && x.Status != StoneStatus.Placed))
            {
                var obj = doc.Objects.FindId(e.ObjectId);
                if (obj == null)
                {
                    e.Status = StoneStatus.Missing; e.Note = "Linked object not found in document"; missing++;
                    RhinoApp.WriteLine($"  {e.Id,-12} MISSING object {e.ObjectId}");
                    continue;
                }

                if (obj.Attributes.GetUserString(DocStore.ObjEntryId) != e.Id)
                {
                    DocStore.Tag(doc, e.ObjectId, e, -1); retagged++;   // repair object text from the table
                }

                var m = StoneMeasurer.Measure(obj);
                if (m == null) { e.Status = StoneStatus.OutOfTolerance; e.Note = "Could not re-measure"; oot++; problems.Add(e.ObjectId); continue; }
                double l = m.Length * toMm, w = m.Width * toMm, d = m.Depth * toMm;
                e.MeasuredLength = l; e.MeasuredWidth = w; e.MeasuredDepth = d;

                if (Matcher.Within(e, l, w, d, tol.CurrentValue, estDepth.CurrentValue, out _))
                {
                    if (e.Status == StoneStatus.Review) { review++; problems.Add(e.ObjectId); }
                    else { e.Status = StoneStatus.Matched; ok++; }
                }
                else
                {
                    e.Status = StoneStatus.OutOfTolerance;
                    e.Note = $"Re-measured {DocStore.Lwd(l, w, d)} vs CSV {DocStore.Lwd(e.Length, e.Width, e.Depth)}";
                    oot++; problems.Add(e.ObjectId);
                    RhinoApp.WriteLine($"  {e.Id,-12} OUT OF TOLERANCE  {e.Note}");
                }
                DocStore.Tag(doc, e.ObjectId, e, e.Status == StoneStatus.Matched ? lM : lR);
            }

            // Objects carrying a stone tag that the table does not link to (usually copies of a tagged stone).
            var linked = new HashSet<Guid>(entries.Where(x => x.IsAssigned).Select(x => x.ObjectId));
            int orphans = 0;
            foreach (var obj in doc.Objects)
            {
                var tag = obj.Attributes.GetUserString(DocStore.ObjEntryId);
                if (string.IsNullOrEmpty(tag) || linked.Contains(obj.Id)) continue;
                var st = obj.Attributes.GetUserString(DocStore.ObjStatus);
                if (st == StoneStatus.Placed || st == StoneStatus.NoStock) continue;   // gems are handled by SM_SyncGems
                orphans++; problems.Add(obj.Id);
                DocStore.SetObjectStatus(doc, obj.Id, "Orphan", $"Tagged '{tag}' but not linked in the table (copy?)");
                RhinoApp.WriteLine($"  ORPHAN       object {obj.Id} tagged '{tag}' is not the linked stone (copy?)");
            }

            DocStore.Save(doc, entries);

            if (selectProblems.CurrentValue && problems.Count > 0)
            {
                doc.Objects.UnselectAll();
                foreach (var id in problems) doc.Objects.Select(id);
            }
            doc.Views.Redraw();

            RhinoApp.WriteLine($"Validate: {ok} OK, {review} review, {oot} out of tolerance, {missing} missing, {orphans} orphan tags, " +
                               $"{retagged} object tags repaired, {entries.Count(x => !x.IsAssigned)} CSV entries unassigned. " +
                               $"({entries.Count(x => x.Status == StoneStatus.Placed)} gem placements not checked - run SM_SyncGems.)");
            return Result.Success;
        }
    }
}
