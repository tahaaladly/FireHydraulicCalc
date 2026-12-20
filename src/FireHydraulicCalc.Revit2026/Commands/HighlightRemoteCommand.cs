using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using FireHydraulicCalc.Core.Engine;
using FireHydraulicCalc.Core.Models;
using FireHydraulicCalc.Revit2026.Revit;

namespace FireHydraulicCalc.Revit2026.Commands;

[Transaction(TransactionMode.Manual)]
public class HighlightRemoteCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        try
        {
            var uiDoc = commandData.Application.ActiveUIDocument;
            var doc = uiDoc?.Document;
            var view = doc?.ActiveView;
            if (doc == null || view == null)
            {
                TaskDialog.Show("Fire Hydraulics", "No active Revit view found.");
                return Result.Failed;
            }

            var result = App.LastCalculationResult;
            if (result == null)
            {
                var builder = new RevitNetworkBuilder();
                var extraction = builder.BuildFromActiveDocument(doc, new DesignCriteria());
                if (extraction.Network.Pipes.Count == 0)
                {
                    TaskDialog.Show("Fire Hydraulics", "No fire protection piping found in model. Open Hydraulic Calculator first.");
                    return Result.Cancelled;
                }
                result = new DemandCalculator().Calculate(extraction.Network);
                App.LastCalculationResult = result;
            }

            int count = RevitViewHighlighter.HighlightCriticalPath(doc, view, result);
            TaskDialog.Show(
                "Most Remote Path Highlighted",
                $"Highlighted {count} Revit element(s) in view '{view.Name}'.\n\n" +
                $"• Most Remote Node: {result.RemoteArea.MostRemoteNodeId}\n" +
                $"• Total Demand Flow: {result.TotalSystemDemandFlowGpm:0.0} gpm\n" +
                $"• Required Pressure: {result.FinalRequiredSourcePressurePsi:0.0} psi\n\n" +
                $"Legend: Bold Red = Critical Path | Crimson = Most Remote Node | Amber = Active Demand Area");

            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            message = ex.Message;
            return Result.Failed;
        }
    }
}
