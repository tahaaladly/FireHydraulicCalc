using Autodesk.Revit.DB;
using FireHydraulicCalc.Core.Models;

namespace FireHydraulicCalc.Revit2026.Revit;

/// <summary>
/// Highlights the Most Remote Demand Area and Critical Path directly inside the active Revit 2026 view
/// using graphic element overrides (bold red critical path, crimson remote node, amber active zone).
/// </summary>
public static class RevitViewHighlighter
{
    private static readonly Color CriticalRed = new(220, 38, 38);     // Critical path pipes
    private static readonly Color RemoteCrimson = new(153, 27, 27);   // Most remote head/FHC/hydrant
    private static readonly Color ActiveAmber = new(245, 158, 11);    // Other active remote area heads

    public static int HighlightCriticalPath(Document doc, View activeView, HydraulicCalculationResult result)
    {
        int highlighted = 0;
        var solidFillId = new FilteredElementCollector(doc)
            .OfClass(typeof(FillPatternElement))
            .Cast<FillPatternElement>()
            .FirstOrDefault(fp => fp.GetFillPattern().IsSolidFill)?.Id ?? ElementId.InvalidElementId;

        using var tx = new Transaction(doc, "Fire Hydraulics — Highlight Most Remote Path");
        tx.Start();

        var critPipeOgs = BuildOverride(CriticalRed, 8, solidFillId);
        var remoteNodeOgs = BuildOverride(RemoteCrimson, 10, solidFillId);
        var activeNodeOgs = BuildOverride(ActiveAmber, 6, solidFillId);

        foreach (var pr in result.PipeResults.Where(p => p.IsOnCriticalPath))
        {
            if (pr.RevitElementId.HasValue)
            {
                activeView.SetElementOverrides(new ElementId(pr.RevitElementId.Value), critPipeOgs);
                highlighted++;
            }
            foreach (long fid in pr.RevitFittingElementIds)
            {
                activeView.SetElementOverrides(new ElementId(fid), critPipeOgs);
                highlighted++;
            }
        }

        foreach (var nr in result.NodeResults)
        {
            if (!nr.RevitElementId.HasValue) continue;
            var elemId = new ElementId(nr.RevitElementId.Value);
            if (nr.IsMostRemoteNode)
            {
                activeView.SetElementOverrides(elemId, remoteNodeOgs);
                highlighted++;
            }
            else if (nr.IsInRemoteDemandArea)
            {
                activeView.SetElementOverrides(elemId, activeNodeOgs);
                highlighted++;
            }
        }

        tx.Commit();
        return highlighted;
    }

    public static int ResetAllOverridesInView(Document doc, View activeView)
    {
        int cleared = 0;
        var clean = new OverrideGraphicSettings();
        var cats = new[]
        {
            BuiltInCategory.OST_PipeCurves,
            BuiltInCategory.OST_PipeFitting,
            BuiltInCategory.OST_PipeAccessory,
            BuiltInCategory.OST_Sprinklers,
            BuiltInCategory.OST_PlumbingFixtures,
            BuiltInCategory.OST_MechanicalEquipment
        };

        using var tx = new Transaction(doc, "Fire Hydraulics — Reset View Overrides");
        tx.Start();

        foreach (var cat in cats)
        {
            var ids = new FilteredElementCollector(doc, activeView.Id)
                .OfCategory(cat)
                .WhereElementIsNotElementType()
                .ToElementIds();
            foreach (var id in ids)
            {
                activeView.SetElementOverrides(id, clean);
                cleared++;
            }
        }

        tx.Commit();
        return cleared;
    }

    private static OverrideGraphicSettings BuildOverride(Color color, int lineWeight, ElementId solidFillId)
    {
        var ogs = new OverrideGraphicSettings();
        ogs.SetProjectionLineColor(color);
        ogs.SetProjectionLineWeight(lineWeight);
        ogs.SetCutLineColor(color);
        ogs.SetCutLineWeight(lineWeight);
        if (solidFillId != ElementId.InvalidElementId)
        {
            ogs.SetSurfaceForegroundPatternId(solidFillId);
            ogs.SetSurfaceForegroundPatternColor(color);
            ogs.SetSurfaceForegroundPatternVisible(true);
        }
        return ogs;
    }
}
