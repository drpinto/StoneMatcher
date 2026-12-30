using System;
using System.Collections.Generic;
using System.Linq;
using Eto.Drawing;
using Eto.Forms;
using Rhino;

namespace StoneMatcher
{
    /// <summary>
    /// Dockable "Stones" panel: live list of every CSV stone.
    ///   Colorblind-safe palette (blue / orange / white, Okabe-Ito based) plus a symbol column,
    ///   so state never depends on color alone:
    ///   Blue   + "●" = linked object (MatrixGold gem or scan) is in the document.
    ///   Orange + "◐" = in the document but hidden (object hidden or its layer / a parent layer is off).
    ///   White  + "○" = still available.
    /// Clicking rows selects (highlights) and optionally zooms to the linked stones.
    /// Read-only view of the table - it refreshes itself after commands, undo, deletes and document switches.
    /// </summary>
    [System.Runtime.InteropServices.Guid("34d08bd9-d734-4c08-ac53-5d2138a0bd17")]
    public class StonePanel : Panel
    {
        public static Guid PanelId => typeof(StonePanel).GUID;

        class Row
        {
            public StoneEntry E;
            public bool InDoc, Hidden;
            public string Linked, Size, Search;
        }

        static readonly Color InDocRow = Color.FromArgb(189, 222, 247);   // light blue
        static readonly Color HiddenRow = Color.FromArgb(252, 200, 140);  // light orange
        static readonly Color WhiteRow = Colors.White;
        static readonly Color RowText = Colors.Black;

        readonly GridView grid;
        readonly Label summary = new Label { Font = SystemFonts.Bold() };
        readonly Label status = new Label { Wrap = WrapMode.Word };
        readonly DropDown filter = new DropDown();
        readonly SearchBox search = new SearchBox { PlaceholderText = "Search ID, shape or size" };
        readonly CheckBox zoom = new CheckBox { Text = "Zoom to stone", Checked = true };

        List<Row> rows = new List<Row>();
        bool dirty = true, hooked, updatingGrid, highlightQueued;
        string lastTable = null;
        uint lastDoc;

        public StonePanel(uint documentSerialNumber)
        {
            filter.Items.Add("All");
            filter.Items.Add("In document");
            filter.Items.Add("Available");
            filter.Items.Add("Hidden");
            filter.SelectedIndex = 0;
            filter.SelectedIndexChanged += (s, e) => Fill();
            search.TextChanged += (s, e) => Fill();

            grid = new GridView { AllowMultipleSelection = true, ShowHeader = true, GridLines = GridLines.Horizontal };
            grid.Columns.Add(Col("", r => !r.InDoc ? "\u25CB" : r.Hidden ? "\u25D0" : "\u25CF", 24));
            grid.Columns.Add(Col("ID", r => r.E.Id, 90));
            grid.Columns.Add(Col("Shape", r => r.E.Shape, 70));
            grid.Columns.Add(Col("Size L x W x D (mm)", r => r.Size, 140));
            grid.Columns.Add(Col("In document", r => r.Linked, 100));
            grid.Columns.Add(Col("Note", r => r.E.Note, 220));
            grid.CellFormatting += (s, e) =>
            {
                if (e.Item is Row r) { e.BackgroundColor = !r.InDoc ? WhiteRow : r.Hidden ? HiddenRow : InDocRow; e.ForegroundColor = RowText; }
            };
            grid.SelectionChanged += (s, e) => { if (!updatingGrid) QueueHighlight(); };
            grid.CellClick += (s, e) => QueueHighlight();   // re-highlight when the same row is clicked again

            var sync = new Button { Text = "Sync gems" };
            sync.Click += (s, e) => RunCommand("_SM_SyncGems");
            var import = new Button { Text = "Import CSV" };
            import.Click += (s, e) => RunCommand("_SM_ImportCsv");
            var refresh = new Button { Text = "Refresh" };
            refresh.Click += (s, e) => Rebuild();

            var layout = new DynamicLayout { Padding = new Padding(6), Spacing = new Size(4, 4) };
            layout.AddRow(summary);
            layout.AddSeparateRow(Legend("\u25CF In document", InDocRow), Legend("\u25D0 Hidden", HiddenRow), Legend("\u25CB Available", WhiteRow), null);
            layout.BeginHorizontal();
            layout.Add(filter);
            layout.Add(search, true);
            layout.EndHorizontal();
            layout.Add(grid, yscale: true);
            layout.AddSeparateRow(sync, import, refresh, null, zoom);
            layout.AddRow(status);
            Content = layout;
        }

        static Control Legend(string text, Color back) => new Panel
        {
            BackgroundColor = back, Padding = new Padding(6, 2),
            Content = new Label { Text = text, TextColor = RowText }
        };

        static GridColumn Col(string header, Func<Row, string> get, int width) => new GridColumn
        {
            HeaderText = header, Width = width, Editable = false,
            DataCell = new TextBoxCell { Binding = Binding.Delegate(get) }
        };

        // ------------------------------------------------------------ live refresh
        protected override void OnLoadComplete(EventArgs e) { base.OnLoadComplete(e); Hook(true); Rebuild(); }
        protected override void OnUnLoad(EventArgs e) { Hook(false); base.OnUnLoad(e); }

        void Hook(bool on)
        {
            if (on == hooked) return;
            hooked = on;
            if (on)
            {
                RhinoApp.Idle += OnIdle;
                RhinoDoc.AddRhinoObject += MarkDirty;
                RhinoDoc.DeleteRhinoObject += MarkDirty;
                RhinoDoc.UndeleteRhinoObject += MarkDirty;
                RhinoDoc.EndOpenDocument += MarkDirty;
                RhinoDoc.NewDocument += MarkDirty;
                RhinoDoc.CloseDocument += MarkDirty;
                RhinoDoc.ModifyObjectAttributes += MarkDirty;   // Hide / Show
                RhinoDoc.LayerTableEvent += MarkDirty;          // layer on / off
                DocStore.Changed += MarkDirty;
            }
            else
            {
                RhinoApp.Idle -= OnIdle;
                RhinoDoc.AddRhinoObject -= MarkDirty;
                RhinoDoc.DeleteRhinoObject -= MarkDirty;
                RhinoDoc.UndeleteRhinoObject -= MarkDirty;
                RhinoDoc.EndOpenDocument -= MarkDirty;
                RhinoDoc.NewDocument -= MarkDirty;
                RhinoDoc.CloseDocument -= MarkDirty;
                RhinoDoc.ModifyObjectAttributes -= MarkDirty;
                RhinoDoc.LayerTableEvent -= MarkDirty;
                DocStore.Changed -= MarkDirty;
            }
        }

        void MarkDirty(object sender, EventArgs e) => dirty = true;

        void OnIdle(object sender, EventArgs e)
        {
            var doc = RhinoDoc.ActiveDoc;
            uint sn = doc?.RuntimeSerialNumber ?? 0;
            string table = doc?.Strings.GetValue(DocStore.KeyTable) ?? "";
            // Table text comparison also catches Undo/Redo of any StoneMatcher command.
            if (dirty || sn != lastDoc || table != lastTable) Rebuild();
        }

        void Rebuild()
        {
            dirty = false;
            var doc = RhinoDoc.ActiveDoc;
            lastDoc = doc?.RuntimeSerialNumber ?? 0;
            lastTable = doc?.Strings.GetValue(DocStore.KeyTable) ?? "";
            var entries = doc == null ? new List<StoneEntry>() : DocStore.Load(doc);

            rows = entries.Select(en =>
            {
                var obj = en.IsAssigned ? doc.Objects.FindId(en.ObjectId) : null;
                bool inDoc = obj != null;
                string why = inDoc ? HiddenReason(doc, obj) : null;
                string kind = en.Status == StoneStatus.Placed ? "Gem" : "Scan";
                string size = $"{en.Length:0.00} x {en.Width:0.00} x {en.Depth:0.00}{(en.DepthEstimated ? "*" : "")}";
                return new Row
                {
                    E = en, InDoc = inDoc, Hidden = why != null, Size = size,
                    Linked = inDoc ? (why != null ? $"{kind} (hidden: {why})" : kind) : en.IsAssigned ? kind + " deleted" : "Available",
                    Search = $"{en.Id} {en.Shape} {size}"
                };
            }).ToList();

            int total = rows.Count;
            int inDocCount = rows.Count(r => r.InDoc);
            int gems = rows.Count(r => r.InDoc && r.E.Status == StoneStatus.Placed);
            int available = rows.Count(r => !r.E.IsAssigned);
            int deleted = rows.Count(r => r.E.IsAssigned && !r.InDoc);
            int hidden = rows.Count(r => r.Hidden);

            summary.Text = total == 0
                ? "No stone list in this document. Click Import CSV."
                : $"{inDocCount} of {total} in document ({gems} gems, {inDocCount - gems} scans)  |  {available} available" +
                  (hidden > 0 ? $"  |  {hidden} hidden" : "") +
                  (deleted > 0 ? $"  |  {deleted} deleted, click Sync gems" : "");
            Fill();
        }

        void Fill()
        {
            var keep = new HashSet<string>(grid.SelectedItems.OfType<Row>().Select(r => r.E.Id));
            string q = (search.Text ?? "").Trim();
            int f = filter.SelectedIndex;
            var view = rows.Where(r => (f == 0 || (f == 1 ? r.InDoc : f == 2 ? !r.InDoc : r.Hidden)) &&
                                       (q.Length == 0 || r.Search.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            updatingGrid = true;
            try
            {
                grid.DataStore = view;
                grid.SelectedRows = view.Select((r, i) => keep.Contains(r.E.Id) ? i : -1).Where(i => i >= 0).ToList();
            }
            finally { updatingGrid = false; }
        }

        // ------------------------------------------------------------ click -> highlight in Rhino
        void QueueHighlight()
        {
            if (highlightQueued) return;
            highlightQueued = true;
            Application.Instance.AsyncInvoke(() => { highlightQueued = false; Highlight(); });
        }

        void Highlight()
        {
            var doc = RhinoDoc.ActiveDoc;
            if (doc == null) return;
            var sel = grid.SelectedItems.OfType<Row>().ToList();
            if (sel.Count == 0) return;

            doc.Objects.UnselectAll();
            var bb = Rhino.Geometry.BoundingBox.Empty;
            int found = 0;
            var notInDoc = new List<string>();
            var hiddenIds = new List<string>();
            foreach (var r in sel)
            {
                var obj = r.InDoc ? doc.Objects.FindId(r.E.ObjectId) : null;
                if (obj == null) { notInDoc.Add(r.E.Id); continue; }
                if (r.Hidden) hiddenIds.Add($"{r.E.Id} ({HiddenReason(doc, obj)})");
                obj.Select(true);   // hidden or locked objects cannot be selected; they are still framed by the zoom
                bb.Union(obj.Geometry.GetBoundingBox(true));
                found++;
            }

            if (found > 0 && zoom.Checked == true && bb.IsValid)
            {
                double pad = Math.Max(bb.Diagonal.Length * 1.5, 1.0 / DocStore.ToMm(doc)); // at least 1 mm around melee
                bb.Inflate(pad);
                doc.Views.ActiveView?.ActiveViewport.ZoomBoundingBox(bb);
            }
            doc.Views.Redraw();

            status.Text = (found > 0 ? $"Highlighted {found} stone{(found == 1 ? "" : "s")}." : "") +
                          (notInDoc.Count > 0
                              ? $" Not in the document: {string.Join(", ", notInDoc.Take(5))}{(notInDoc.Count > 5 ? "..." : "")}"
                              : "");

            if (hiddenIds.Count > 0)
            {
                status.Text += $" Hidden: {string.Join(", ", hiddenIds.Take(5))}{(hiddenIds.Count > 5 ? "..." : "")}";
                MessageBox.Show(this,
                    $"{hiddenIds.Count} selected stone{(hiddenIds.Count == 1 ? " is" : "s are")} in the document but hidden, so Rhino can't highlight {(hiddenIds.Count == 1 ? "it" : "them")}:\n\n" +
                    string.Join("\n", hiddenIds.Take(15)) + (hiddenIds.Count > 15 ? "\n..." : "") +
                    "\n\nUse Show / ShowSelected for hidden objects, or turn the layer on.",
                    "Hidden stones", MessageBoxType.Warning);
            }
        }

        /// <summary>Null if visible; otherwise why the object is hidden.</summary>
        static string HiddenReason(RhinoDoc doc, Rhino.DocObjects.RhinoObject obj)
        {
            if (obj.IsHidden || obj.Attributes.Mode == Rhino.DocObjects.ObjectMode.Hidden) return "object hidden";
            var layer = doc.Layers.FindIndex(obj.Attributes.LayerIndex);
            for (int guard = 0; layer != null && guard < 32; guard++)
            {
                if (!layer.IsVisible) return $"layer '{layer.FullPath}' off";
                layer = layer.ParentLayerId == Guid.Empty ? null : doc.Layers.FindId(layer.ParentLayerId);
            }
            return null;
        }

        void RunCommand(string script)
        {
            if (Rhino.Commands.Command.InCommand()) { status.Text = "Finish the current command first."; return; }
            RhinoApp.RunScript(script, false);
        }
    }
}
