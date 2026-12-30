using System.Linq;
using Rhino;
using Rhino.Commands;
using Rhino.DocObjects;
using Rhino.Input;
using Rhino.Input.Custom;

namespace StoneMatcher
{
    [System.Runtime.InteropServices.Guid("487c5d35-b025-4aa7-9001-bc5f6cedf06b")]
    public class SM_Unassign : Command
    {
        public override string EnglishName => "SM_Unassign";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            var entries = DocStore.Load(doc);
            var go = new GetObject();
            go.SetCommandPrompt("Select stones to unlink from the CSV");
            go.GeometryFilter = ObjectType.Mesh | ObjectType.Brep | ObjectType.Extrusion | ObjectType.SubD;
            if (go.GetMultiple(1, 0) != GetResult.Object) return go.CommandResult();

            int lay = DocStore.UnmatchedLayer(doc), n = 0;
            for (int i = 0; i < go.ObjectCount; i++)
            {
                var id = go.Object(i).ObjectId;
                bool gem = false;
                foreach (var e in entries.Where(x => x.ObjectId == id)) { gem |= e.Status == StoneStatus.Placed; e.ClearAssignment(); n++; }
                DocStore.Untag(doc, id, gem ? -1 : lay);
            }
            DocStore.Save(doc, entries);
            doc.Views.Redraw();
            RhinoApp.WriteLine($"Unlinked {n} stone(s). Their CSV entries are open for matching again.");
            return Result.Success;
        }
    }
}
