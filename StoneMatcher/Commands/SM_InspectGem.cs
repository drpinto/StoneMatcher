using Rhino;
using Rhino.Commands;
using Rhino.DocObjects;
using Rhino.Input;
using Rhino.Input.Custom;

namespace StoneMatcher
{
    /// <summary>Prints everything attached to one object - use on a MatrixGold gem to see how it can be identified.</summary>
    [System.Runtime.InteropServices.Guid("c41e7b02-9a3d-4f6e-8b15-7d2a64e0f93c")]
    public class SM_InspectGem : Command
    {
        public override string EnglishName => "SM_InspectGem";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            var go = new GetObject();
            go.SetCommandPrompt("Select one gem to inspect");
            if (go.Get() != GetResult.Object) return go.CommandResult();
            var obj = go.Object(0).Object();
            if (obj == null) return Result.Failure;

            RhinoApp.WriteLine($"Type: {obj.ObjectType} ({obj.GetType().Name})   Geometry: {obj.Geometry?.GetType().Name}");
            RhinoApp.WriteLine($"Layer: {doc.Layers[obj.Attributes.LayerIndex].FullPath}   Name: '{obj.Attributes.Name}'");
            if (obj is InstanceObject io) RhinoApp.WriteLine($"Block definition: {io.InstanceDefinition?.Name}");

            void Strings(string label, System.Collections.Specialized.NameValueCollection nv)
            {
                RhinoApp.WriteLine($"{label}: {nv?.Count ?? 0}");
                if (nv != null) foreach (string k in nv.AllKeys) RhinoApp.WriteLine($"   {k} = {nv[k]}");
            }
            Strings("Attribute user text", obj.Attributes.GetUserStrings());
            Strings("Geometry user text", obj.Geometry?.GetUserStrings());

            RhinoApp.WriteLine($"Attribute user data: {obj.Attributes.UserData.Count}");
            foreach (var ud in obj.Attributes.UserData) RhinoApp.WriteLine($"   {ud.GetType().FullName}  '{ud.Description}'");
            if (obj.Geometry != null)
            {
                RhinoApp.WriteLine($"Geometry user data: {obj.Geometry.UserData.Count}");
                foreach (var ud in obj.Geometry.UserData) RhinoApp.WriteLine($"   {ud.GetType().FullName}  '{ud.Description}'");
            }

            var m = StoneMeasurer.Measure(obj);
            if (m != null)
            {
                double k = DocStore.ToMm(doc);
                RhinoApp.WriteLine($"Measured: {DocStore.Lwd(m.Length * k, m.Width * k, m.Depth * k)} mm   outline fill {m.Fill:0.000}   table found: {m.TableFound}");
            }
            return Result.Success;
        }
    }
}
