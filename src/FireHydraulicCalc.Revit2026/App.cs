using System.Reflection;
using Autodesk.Revit.UI;
using FireHydraulicCalc.Core.Models;
using FireHydraulicCalc.Revit2026.Commands;
using FireHydraulicCalc.Revit2026.Resources;

namespace FireHydraulicCalc.Revit2026;

/// <summary>
/// Revit 2026 External Application entry point.
/// Creates the "Fire Hydraulics" ribbon tab with calculation, remote path highlighting, and reporting tools.
/// </summary>
public class App : IExternalApplication
{
    public const string TabName = "Fire Hydraulics";

    /// <summary>Caches the most recent calculation result for quick export or highlighting commands.</summary>
    public static HydraulicCalculationResult? LastCalculationResult { get; set; }

    public Result OnStartup(UIControlledApplication application)
    {
        try
        {
            application.CreateRibbonTab(TabName);
        }
        catch
        {
            // Tab already exists in this session
        }

        string assemblyPath = Assembly.GetExecutingAssembly().Location;

        // Panel 1: Calculation
        var calcPanel = application.CreateRibbonPanel(TabName, "Hydraulic Analysis");
        var btnCalcData = new PushButtonData(
            "FireHyd_Calculator",
            "Hydraulic\nCalculator",
            assemblyPath,
            typeof(HydraulicCalcCommand).FullName)
        {
            ToolTip = "Open the NFPA 13/14/20/24 Fire Fighting Hydraulic Calculator (Elite Fire-style most remote demand analysis).",
            LongDescription = "Reads pipes, fittings, sprinklers, FHC cabinets, landing valves, and fire hydrants from the active Revit 2026 model, computes Hazen-Williams losses, balances tree/looped networks, finds the most remote demand area, and sizes the fire pump.",
            LargeImage = IconGenerator.CreateRibbonIcon("FF", "#DC2626", 32),
            Image = IconGenerator.CreateRibbonIcon("FF", "#DC2626", 16)
        };
        calcPanel.AddItem(btnCalcData);

        // Panel 2: Visualization & Export
        var visPanel = application.CreateRibbonPanel(TabName, "Remote Path & Reports");

        var btnHighlight = new PushButtonData(
            "FireHyd_Highlight",
            "Highlight\nRemote Area",
            assemblyPath,
            typeof(HighlightRemoteCommand).FullName)
        {
            ToolTip = "Highlight the most hydraulically remote node, active demand area, and critical pipe path in the active Revit view.",
            LargeImage = IconGenerator.CreateRibbonIcon("CR", "#B91C1C", 32),
            Image = IconGenerator.CreateRibbonIcon("CR", "#B91C1C", 16)
        };

        var btnReset = new PushButtonData(
            "FireHyd_ResetHighlight",
            "Reset\nView Colors",
            assemblyPath,
            typeof(ResetHighlightCommand).FullName)
        {
            ToolTip = "Remove temporary graphic color overrides applied by Fire Hydraulics.",
            LargeImage = IconGenerator.CreateRibbonIcon("RS", "#475569", 32),
            Image = IconGenerator.CreateRibbonIcon("RS", "#475569", 16)
        };

        var btnExport = new PushButtonData(
            "FireHyd_ExportReport",
            "Export\nReport",
            assemblyPath,
            typeof(ExportReportCommand).FullName)
        {
            ToolTip = "Export the latest hydraulic calculation report as printable HTML (with N^1.85 curve) or CSV.",
            LargeImage = IconGenerator.CreateRibbonIcon("RP", "#0F766E", 32),
            Image = IconGenerator.CreateRibbonIcon("RP", "#0F766E", 16)
        };

        visPanel.AddItem(btnHighlight);
        visPanel.AddItem(btnReset);
        visPanel.AddSeparator();
        visPanel.AddItem(btnExport);

        return Result.Succeeded;
    }

    public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
}
