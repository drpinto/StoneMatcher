using System;
using System.Linq;
using Rhino;
using Rhino.Commands;
using Rhino.Input;

namespace StoneMatcher
{
    [System.Runtime.InteropServices.Guid("3a6ec48c-d6d1-4db1-846d-525152eb9a19")]
    public class SM_Find : Command
    {
        public override string EnglishName => "SM_Find";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            var entries = DocStore.Load(doc);
            string id = "";
            if (RhinoGet.GetString("Stone ID from CSV", false, ref id) != Result.Success) return Result.Cancel;
            var e = entries.FirstOrDefault(x => string.Equals(x.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));
            if (e == null) { RhinoApp.WriteLine($"'{id}' is not in the stone list."); return Result.Nothing; }

            RhinoApp.WriteLine($"{e.Id}: {e.Shape} CSV {DocStore.Lwd(e.Length, e.Width, e.Depth)}{(e.DepthEstimated ? " (depth est.)" : "")} | " +
                               $"{e.Status} {(e.IsAssigned ? "measured " + DocStore.Lwd(e.MeasuredLength, e.MeasuredWidth, e.MeasuredDepth) : "")} {e.Note}");
            if (!e.IsAssigned) return Result.Success;

            var obj = doc.Objects.FindId(e.ObjectId);
            if (obj == null) { RhinoApp.WriteLine("Linked object is missing - run SM_Validate."); return Result.Nothing; }
            doc.Objects.UnselectAll();
            obj.Select(true);
            var bb = obj.Geometry.GetBoundingBox(true);
            bb.Inflate(bb.Diagonal.Length);
            doc.Views.ActiveView?.ActiveViewport.ZoomBoundingBox(bb);
            doc.Views.Redraw();
            return Result.Success;
        }
    }
}
