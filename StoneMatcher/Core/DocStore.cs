using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using Rhino;
using Rhino.DocObjects;

namespace StoneMatcher
{
    /// <summary>
    /// Persistence. The whole stone table is saved as tab-separated text in the document string table
    /// (Rhino: Document Properties / GetDocumentUserText), so it is written into the .3dm and survives reloads.
    /// Each linked object also carries Attribute User Text so the link is visible in the Properties panel.
    /// </summary>
    public static class DocStore
    {
        public const string KeyTable = "StoneMatcher.Table";
        public const string KeyTol = "StoneMatcher.ToleranceMM";
        public const string KeySource = "StoneMatcher.SourceCsv";
        public const string KeyGemTol = "StoneMatcher.GemToleranceMM";
        public const string KeyGemLayer = "StoneMatcher.GemLayerFilter";
        public const string KeyShortfall = "StoneMatcher.GemShortfall";

        public const string ObjEntryId = "StoneMatcher.EntryId";
        public const string ObjShape = "StoneMatcher.Shape";
        public const string ObjCsv = "StoneMatcher.CsvLxWxD";
        public const string ObjMeasured = "StoneMatcher.MeasuredLxWxD";
        public const string ObjStatus = "StoneMatcher.Status";
        public const string ObjNote = "StoneMatcher.Note";
        static readonly string[] ObjKeys = { ObjEntryId, ObjShape, ObjCsv, ObjMeasured, ObjStatus, ObjNote };

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        const string Header = "#StoneMatcher v1\tId\tShape\tL\tW\tD\tDepthEst\tObjectId\tmL\tmW\tmD\tStatus\tNote";

        // ------------------------------------------------------------ table
        public static List<StoneEntry> Load(RhinoDoc doc)
        {
            var list = new List<StoneEntry>();
            var text = doc.Strings.GetValue(KeyTable);
            if (string.IsNullOrEmpty(text)) return list;
            foreach (var line in text.Split('\n'))
            {
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var c = line.TrimEnd('\r').Split('\t');
                if (c.Length < 12) continue;
                list.Add(new StoneEntry
                {
                    Id = c[0], Shape = c[1],
                    Length = D(c[2]), Width = D(c[3]), Depth = D(c[4]),
                    DepthEstimated = c[5] == "1",
                    ObjectId = Guid.TryParse(c[6], out var g) ? g : Guid.Empty,
                    MeasuredLength = D(c[7]), MeasuredWidth = D(c[8]), MeasuredDepth = D(c[9]),
                    Status = c[10], Note = c[11]
                });
            }
            return list;
        }

        public static void Save(RhinoDoc doc, List<StoneEntry> list)
        {
            var sb = new StringBuilder(Header).Append('\n');
            foreach (var e in list)
                sb.Append(string.Join("\t", Clean(e.Id), Clean(e.Shape), F(e.Length), F(e.Width), F(e.Depth),
                    e.DepthEstimated ? "1" : "0", e.IsAssigned ? e.ObjectId.ToString() : "",
                    F(e.MeasuredLength), F(e.MeasuredWidth), F(e.MeasuredDepth), Clean(e.Status), Clean(e.Note))).Append('\n');
            doc.Strings.SetString(KeyTable, sb.ToString());
            Changed?.Invoke(null, EventArgs.Empty);
        }

        /// <summary>Raised whenever the table is saved (the Stones panel listens to this).</summary>
        public static event EventHandler Changed;

        public static double GetTolerance(RhinoDoc doc, double fallback = 0.1) =>
            double.TryParse(doc.Strings.GetValue(KeyTol), NumberStyles.Float, Inv, out var t) && t > 0 ? t : fallback;

        public static void SetTolerance(RhinoDoc doc, double tol) => doc.Strings.SetString(KeyTol, F(tol));

        public static double GetGemTolerance(RhinoDoc doc) =>
            double.TryParse(doc.Strings.GetValue(KeyGemTol), NumberStyles.Float, Inv, out var t) && t > 0 ? t : 0.02;
        public static void SetGemTolerance(RhinoDoc doc, double tol) => doc.Strings.SetString(KeyGemTol, F(tol));
        public static string GetGemLayerFilter(RhinoDoc doc) => doc.Strings.GetValue(KeyGemLayer) ?? "Gem";
        public static void SetGemLayerFilter(RhinoDoc doc, string s) => doc.Strings.SetString(KeyGemLayer, s ?? "");

        public static void TagGemNoStock(RhinoDoc doc, ScanItem g)
        {
            var obj = doc.Objects.FindId(g.ObjectId); if (obj == null) return;
            var a = obj.Attributes.Duplicate();
            foreach (var k in ObjKeys) a.SetUserString(k, null);
            a.SetUserString(ObjMeasured, Lwd(g.L, g.W, g.D));
            a.SetUserString(ObjStatus, StoneStatus.NoStock);
            a.SetUserString(ObjNote, g.Note);
            doc.Objects.ModifyAttributes(obj, a, true);
        }

        // ------------------------------------------------------------ object tags
        public static void Tag(RhinoDoc doc, Guid id, StoneEntry e, int layer, bool setName = true)
        {
            var obj = doc.Objects.FindId(id); if (obj == null) return;
            var a = obj.Attributes.Duplicate();
            a.SetUserString(ObjEntryId, e.Id);
            a.SetUserString(ObjShape, e.Shape);
            a.SetUserString(ObjCsv, Lwd(e.Length, e.Width, e.Depth) + (e.DepthEstimated ? " (depth est.)" : ""));
            a.SetUserString(ObjMeasured, Lwd(e.MeasuredLength, e.MeasuredWidth, e.MeasuredDepth));
            a.SetUserString(ObjStatus, e.Status);
            a.SetUserString(ObjNote, e.Note);
            if (setName) a.Name = e.Id;
            if (layer >= 0) a.LayerIndex = layer;
            doc.Objects.ModifyAttributes(obj, a, true);
        }

        public static void TagUnmatched(RhinoDoc doc, ScanItem s, int layer)
        {
            var obj = doc.Objects.FindId(s.ObjectId); if (obj == null) return;
            var a = obj.Attributes.Duplicate();
            foreach (var k in ObjKeys) a.SetUserString(k, null);
            a.SetUserString(ObjMeasured, Lwd(s.L, s.W, s.D));
            a.SetUserString(ObjStatus, "NoMatch");
            a.SetUserString(ObjNote, s.Note);
            if (layer >= 0) a.LayerIndex = layer;
            doc.Objects.ModifyAttributes(obj, a, true);
        }

        public static void Untag(RhinoDoc doc, Guid id, int layer)
        {
            var obj = doc.Objects.FindId(id); if (obj == null) return;
            var a = obj.Attributes.Duplicate();
            if (a.Name == a.GetUserString(ObjEntryId)) a.Name = "";
            foreach (var k in ObjKeys) a.SetUserString(k, null);
            if (layer >= 0) a.LayerIndex = layer;
            doc.Objects.ModifyAttributes(obj, a, true);
        }

        public static void SetObjectStatus(RhinoDoc doc, Guid id, string status, string note)
        {
            var obj = doc.Objects.FindId(id); if (obj == null) return;
            var a = obj.Attributes.Duplicate();
            a.SetUserString(ObjStatus, status);
            a.SetUserString(ObjNote, note);
            doc.Objects.ModifyAttributes(obj, a, true);
        }

        // ------------------------------------------------------------ layers
        public static int Layer(RhinoDoc doc, string child, Color color)
        {
            int pi = doc.Layers.FindByFullPath("Stones", -1);
            if (pi < 0) pi = doc.Layers.Add(new Layer { Name = "Stones" });
            int ci = doc.Layers.FindByFullPath("Stones::" + child, -1);
            if (ci < 0) ci = doc.Layers.Add(new Layer { Name = child, ParentLayerId = doc.Layers[pi].Id, Color = color });
            return ci;
        }
        public static int MatchedLayer(RhinoDoc d) => Layer(d, "Matched", Color.FromArgb(40, 160, 70));
        public static int ReviewLayer(RhinoDoc d) => Layer(d, "Review", Color.FromArgb(230, 150, 0));
        public static int UnmatchedLayer(RhinoDoc d) => Layer(d, "Unmatched", Color.FromArgb(210, 40, 40));

        // ------------------------------------------------------------ formatting
        public static string Lwd(double l, double w, double d) => $"{l.ToString("0.000", Inv)} x {w.ToString("0.000", Inv)} x {d.ToString("0.000", Inv)}";
        public static string F(double v) => v.ToString("0.####", Inv);
        static double D(string s) => double.TryParse(s, NumberStyles.Float, Inv, out var v) ? v : 0;
        static string Clean(string s) => (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
        public static double ToMm(RhinoDoc doc) => RhinoMath.UnitScale(doc.ModelUnitSystem, UnitSystem.Millimeters);
    }
}
