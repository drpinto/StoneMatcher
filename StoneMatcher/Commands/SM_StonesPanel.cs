using Rhino;
using Rhino.Commands;

namespace StoneMatcher
{
    [System.Runtime.InteropServices.Guid("9d7f5309-22f0-4cdf-b380-1eb2faeb3112")]
    public class SM_StonesPanel : Command
    {
        public override string EnglishName => "SM_StonesPanel";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            Rhino.UI.Panels.OpenPanel(StonePanel.PanelId);
            return Result.Success;
        }
    }
}
