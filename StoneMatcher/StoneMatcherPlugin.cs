using Rhino.PlugIns;
using Rhino.UI;

namespace StoneMatcher
{
    /// <summary>
    /// All persistent data lives in the document (doc.Strings + object user text),
    /// so the plug-in itself is stateless. Reopen a .3dm and every command picks up where it left off.
    /// </summary>
    public class StoneMatcherPlugin : PlugIn
    {
        public StoneMatcherPlugin() { Instance = this; }
        public static StoneMatcherPlugin Instance { get; private set; }

        // Load at startup so Rhino can restore the Stones panel with the window layout.
        public override PlugInLoadTime LoadTime => PlugInLoadTime.AtStartup;

        protected override LoadReturnCode OnLoad(ref string errorMessage)
        {
            System.Drawing.Icon icon = null;
            using (var s = typeof(StoneMatcherPlugin).Assembly.GetManifestResourceStream("StoneMatcher.StonePanel.ico"))
                if (s != null) icon = new System.Drawing.Icon(s);
            Panels.RegisterPanel(this, typeof(StonePanel), "Stones", icon);
            return LoadReturnCode.Success;
        }
    }
}
