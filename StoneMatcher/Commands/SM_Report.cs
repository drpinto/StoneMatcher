using System.IO;
using System.Linq;
using System.Text;
using Rhino;
using Rhino.Commands;
using Rhino.Input;
using Rhino.Input.Custom;

namespace StoneMatcher
{
    [System.Runtime.InteropServices.Guid("269e35d4-0fac-4186-8142-50eb34bf6887")]
    public class SM_Report : Command
    {
        public override string EnglishName => "SM_Report";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            var entries = DocStore.Load(doc);
            if (entries.Count == 0) { RhinoApp.WriteLine("No stone list in this document."); return Result.Nothing; }

            RhinoApp.WriteLine($"Source CSV: {doc.Strings.GetValue(DocStore.KeySource)}   Tolerance: {DocStore.GetTolerance(doc):0.###} mm");
            RhinoApp.WriteLine($"{"ID",-12} {"Shape",-9} {"CSV LxWxD",-26} {"Measured LxWxD",-26} Status");
            foreach (var e in entries)
                RhinoApp.WriteLine($"{e.Id,-12} {e.Shape,-9} {DocStore.Lwd(e.Length, e.Width, e.Depth) + (e.DepthEstimated ? "*" : ""),-26} " +
                                   $"{(e.IsAssigned ? DocStore.Lwd(e.MeasuredLength, e.MeasuredWidth, e.MeasuredDepth) : "-"),-26} {e.Status} {e.Note}");
            RhinoApp.WriteLine("* depth from shape preset");
            foreach (var g in entries.GroupBy(e => e.Status)) RhinoApp.WriteLine($"  {g.Key}: {g.Count()}");

            var go = new GetOption();
            go.SetCommandPrompt("Export report to CSV?");
            int iYes = go.AddOption("Export");
            go.AcceptNothing(true);
            if (go.Get() != GetResult.Option) return Result.Success;

            string path = "";
            if (mode == RunMode.Interactive)
            {
                var fd = new Rhino.UI.SaveFileDialog { Filter = "CSV files (*.csv)|*.csv", DefaultExt = "csv", FileName = "StoneMatch_Report.csv" };
                if (!fd.ShowSaveDialog()) return Result.Cancel;
                path = fd.FileName;
            }
            else if (RhinoGet.GetString("Report path", false, ref path) != Result.Success) return Result.Cancel;

            var sb = new StringBuilder("ID,Shape,CSV_L,CSV_W,CSV_D,DepthEstimated,Meas_L,Meas_W,Meas_D,dL,dW,dD,Status,ObjectId,Note\n");
            foreach (var e in entries)
            {
                string M(double v) => e.IsAssigned ? DocStore.F(v) : "";
                sb.AppendLine(string.Join(",", Q(e.Id), Q(e.Shape), DocStore.F(e.Length), DocStore.F(e.Width), DocStore.F(e.Depth),
                    e.DepthEstimated ? "Y" : "N", M(e.MeasuredLength), M(e.MeasuredWidth), M(e.MeasuredDepth),
                    M(e.MeasuredLength - e.Length), M(e.MeasuredWidth - e.Width), M(e.MeasuredDepth - e.Depth),
                    e.Status, e.IsAssigned ? e.ObjectId.ToString() : "", Q(e.Note)));
            }
            File.WriteAllText(path, sb.ToString());
            RhinoApp.WriteLine("Report written: " + path);
            return Result.Success;
        }

        static string Q(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
    }
}
