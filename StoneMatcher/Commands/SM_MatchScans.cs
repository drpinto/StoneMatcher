using System;
using System.Collections.Generic;
using System.Linq;
using Rhino;
using Rhino.Commands;
using Rhino.DocObjects;
using Rhino.Geometry;
using Rhino.Input;
using Rhino.Input.Custom;

namespace StoneMatcher
{
    [System.Runtime.InteropServices.Guid("d65e7d32-6f3b-4d94-9487-91e40e96f884")]
    public class SM_MatchScans : Command
    {
        public override string EnglishName => "SM_MatchScans";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            var entries = DocStore.Load(doc);
            if (entries.Count == 0) { RhinoApp.WriteLine("No stone list in this document. Run SM_ImportCsv first."); return Result.Nothing; }

            var tol = new OptionDouble(DocStore.GetTolerance(doc), 0.001, 10);
            var orient = new OptionToggle(true, "No", "Yes");
            var estDepth = new OptionToggle(false, "Ignore", "Check");
            var reassign = new OptionToggle(false, "No", "Yes");

            var go = new GetObject();
            go.SetCommandPrompt("Select scanned stones");
            go.GeometryFilter = ObjectType.Mesh | ObjectType.Brep | ObjectType.Extrusion | ObjectType.SubD | ObjectType.InstanceReference;
            go.GroupSelect = true;
            go.SubObjectSelect = false;
            while (true)
            {
                go.ClearCommandOptions();
                go.AddOptionDouble("ToleranceMM", ref tol);
                go.AddOptionToggle("Orient", ref orient);
                go.AddOptionToggle("EstimatedDepth", ref estDepth);
                go.AddOptionToggle("Reassign", ref reassign);
                var r = go.GetMultiple(1, 0);
                if (r == GetResult.Option) { go.EnablePreSelect(false, true); continue; }
                if (r != GetResult.Object) return go.CommandResult();
                break;
            }

            double toMm = DocStore.ToMm(doc);
            DocStore.SetTolerance(doc, tol.CurrentValue);
            var scans = new List<ScanItem>();
            int skipped = 0, failed = 0;

            for (int i = 0; i < go.ObjectCount; i++)
            {
                var obj = go.Object(i).Object();
                if (obj == null) continue;
                Guid id = obj.Id;

                int existing = entries.FindIndex(e => e.ObjectId == id);
                if (existing >= 0)
                {
                    if (!reassign.CurrentValue) { skipped++; continue; }
                    entries[existing].ClearAssignment();
                }

                var m = StoneMeasurer.Measure(obj);
                if (m == null) { failed++; RhinoApp.WriteLine($"  Could not measure object {id}"); continue; }

                if (orient.CurrentValue)
                {
                    // Table up (+Z), length along X, stays where it is.
                    var xf = Transform.PlaneToPlane(m.Frame, new Plane(m.Frame.Origin, Vector3d.XAxis, Vector3d.YAxis));
                    var nid = doc.Objects.Transform(id, xf, true);
                    if (nid != Guid.Empty) id = nid;
                }

                scans.Add(new ScanItem { ObjectId = id, L = m.Length * toMm, W = m.Width * toMm, D = m.Depth * toMm, TableFound = m.TableFound });
            }

            Matcher.Run(entries, scans, tol.CurrentValue, estDepth.CurrentValue);

            int lM = DocStore.MatchedLayer(doc), lR = DocStore.ReviewLayer(doc), lU = DocStore.UnmatchedLayer(doc);
            foreach (var s in scans)
            {
                if (s.Entry >= 0)
                {
                    var e = entries[s.Entry];
                    e.ObjectId = s.ObjectId;
                    e.MeasuredLength = s.L; e.MeasuredWidth = s.W; e.MeasuredDepth = s.D;
                    e.Status = s.Review ? StoneStatus.Review : StoneStatus.Matched;
                    e.Note = s.Note;
                    DocStore.Tag(doc, s.ObjectId, e, s.Review ? lR : lM);
                    RhinoApp.WriteLine($"  {e.Id,-12} {DocStore.Lwd(s.L, s.W, s.D)}  -> {e.Status}{(s.Note.Length > 0 ? "  (" + s.Note + ")" : "")}");
                }
                else
                {
                    DocStore.TagUnmatched(doc, s, lU);
                    RhinoApp.WriteLine($"  NO MATCH     {DocStore.Lwd(s.L, s.W, s.D)}  {s.Note}");
                }
            }

            DocStore.Save(doc, entries);
            doc.Views.Redraw();

            int ok = scans.Count(s => s.Entry >= 0 && !s.Review), rev = scans.Count(s => s.Review), no = scans.Count(s => s.Entry < 0);
            RhinoApp.WriteLine($"StoneMatcher: {ok} matched, {rev} review, {no} unmatched, {skipped} already linked (skipped), {failed} failed. " +
                               $"CSV entries still open: {entries.Count(e => !e.IsAssigned)}. Tolerance {tol.CurrentValue:0.###} mm.");
            return Result.Success;
        }
    }
}
