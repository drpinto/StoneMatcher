using System.Collections.Generic;
using System.Linq;
using Rhino;
using Rhino.Commands;
using Rhino.Input;
using Rhino.Input.Custom;

namespace StoneMatcher
{
    [System.Runtime.InteropServices.Guid("6b07db44-83b1-4f0c-9fa7-e99a9187265b")]
    public class SM_ImportCsv : Command
    {
        public override string EnglishName => "SM_ImportCsv";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            var existing = DocStore.Load(doc);
            bool append = false;
            if (existing.Count > 0)
            {
                var go = new GetOption();
                go.SetCommandPrompt($"Document already has {existing.Count} stones ({existing.Count(e => e.IsAssigned)} linked)");
                int iRep = go.AddOption("Replace");
                int iApp = go.AddOption("Append");
                if (go.Get() != GetResult.Option) return Result.Cancel;
                append = go.OptionIndex() == iApp;
            }

            string path = "";
            if (mode == RunMode.Interactive)
            {
                var fd = new Rhino.UI.OpenFileDialog { Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*", Title = "Stone list CSV" };
                if (!fd.ShowOpenDialog()) return Result.Cancel;
                path = fd.FileName;
            }
            else if (RhinoGet.GetString("CSV path", false, ref path) != Result.Success) return Result.Cancel;

            var warnings = new List<string>();
            var ids = append ? existing.Select(e => e.Id) : Enumerable.Empty<string>();
            List<StoneEntry> loaded;
            try { loaded = CsvLoader.Load(path, ids, warnings); }
            catch (System.Exception ex) { RhinoApp.WriteLine("Could not read CSV: " + ex.Message); return Result.Failure; }

            if (loaded.Count == 0) { warnings.ForEach(RhinoApp.WriteLine); RhinoApp.WriteLine("No stones imported."); return Result.Failure; }

            List<StoneEntry> table;
            if (append) table = existing.Concat(loaded).ToList();
            else
            {
                int lay = DocStore.UnmatchedLayer(doc);
                foreach (var e in existing.Where(e => e.IsAssigned)) DocStore.Untag(doc, e.ObjectId, e.Status == StoneStatus.Placed ? -1 : lay);
                table = loaded;
            }

            DocStore.Save(doc, table);
            doc.Strings.SetString(DocStore.KeySource, path);
            foreach (var w in warnings) RhinoApp.WriteLine("  " + w);
            int est = loaded.Count(e => e.DepthEstimated);
            RhinoApp.WriteLine($"Imported {loaded.Count} stones ({est} with preset depth). Table now has {table.Count}. Run SM_MatchScans next.");
            doc.Views.Redraw();
            return Result.Success;
        }
    }
}
