using System.IO;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using FireHydraulicCalc.Core.Reporting;
using Microsoft.Win32;

namespace FireHydraulicCalc.Revit2026.Commands;

[Transaction(TransactionMode.ReadOnly)]
public class ExportReportCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var result = App.LastCalculationResult;
        if (result == null)
        {
            TaskDialog.Show("Fire Hydraulics", "Run a hydraulic calculation first before exporting a report.");
            return Result.Cancelled;
        }

        var dlg = new SaveFileDialog
        {
            Title = "Export Fire Fighting Hydraulic Report",
            Filter = "HTML Report (*.html)|*.html|CSV Spreadsheet (*.csv)|*.csv",
            FileName = $"FireHydraulicReport_{DateTime.Now:yyyyMMdd_HHmm}.html"
        };

        if (dlg.ShowDialog() != true)
            return Result.Cancelled;

        string content = dlg.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)
            ? EliteReportExporter.GenerateCsvExport(result)
            : EliteReportExporter.GenerateHtmlReport(result);

        File.WriteAllText(dlg.FileName, content);
        TaskDialog.Show("Fire Hydraulics", $"Report exported successfully to:\n{dlg.FileName}");
        return Result.Succeeded;
    }
}
