using Rhino;
using Rhino.Commands;

namespace StoneMatcher
{
    [System.Runtime.InteropServices.Guid("8f3c2a71-5d4e-4b9a-a6c1-2e7f90b3d415")]
    public class SM_Inventory : Command
    {
        public override string EnglishName => "SM_Inventory";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            var entries = DocStore.Load(doc);
            if (entries.Count == 0) { RhinoApp.WriteLine("No stone list in this document."); return Result.Nothing; }
            Inventory.Print(doc, entries);
            return Result.Success;
        }
    }
}
