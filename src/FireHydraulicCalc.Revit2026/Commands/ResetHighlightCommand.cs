using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using FireHydraulicCalc.Revit2026.Revit;

namespace FireHydraulicCalc.Revit2026.Commands;

[Transaction(TransactionMode.Manual)]
public class ResetHighlightCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var doc = commandData.Application.ActiveUIDocument?.Document;
        var view = doc?.ActiveView;
        if (doc == null || view == null)
        {
            TaskDialog.Show("Fire Hydraulics", "No active Revit view found.");
            return Result.Failed;
        }

        int cleared = RevitViewHighlighter.ResetAllOverridesInView(doc, view);
        TaskDialog.Show("Fire Hydraulics", $"Cleared temporary graphic overrides on {cleared} MEP elements in '{view.Name}'.");
        return Result.Succeeded;
    }
}
