using Autodesk.Revit.DB;
using FireHydraulicCalc.Core.Models;
using FireHydraulicCalc.Core.Utilities;
using UnitSystem = FireHydraulicCalc.Core.Models.UnitSystem;

namespace FireHydraulicCalc.Revit2026.Revit;

/// <summary>
/// Writes calculated hydraulic results back onto Revit 2026 elements (Pipes, Sprinklers, FHC, Hydrants)
/// inside a Revit Transaction. Updates built-in Comments or matching custom parameters (FF_Flow, FF_Pressure, etc.).
/// </summary>
public static class RevitParameterWriter
{
    public static int WriteResultsToModel(Document doc, HydraulicCalculationResult result)
    {
        int updatedCount = 0;
        bool isSi = result.Criteria.DisplayUnits == UnitSystem.SI;

        using var tx = new Transaction(doc, "Fire Hydraulics — Write Calculation Results");
        tx.Start();

        foreach (var pr in result.PipeResults)
        {
            if (!pr.RevitElementId.HasValue) continue;
            var elem = doc.GetElement(new ElementId(pr.RevitElementId.Value));
            if (elem == null) continue;

            string flowTxt = isSi
                ? $"{UnitConverter.GpmToLpm(Math.Abs(pr.FlowGpm)):0.0} L/min"
                : $"{Math.Abs(pr.FlowGpm):0.0} gpm";
            string velTxt = isSi
                ? $"{UnitConverter.FpsToMps(pr.VelocityFps):0.00} m/s"
                : $"{pr.VelocityFps:0.00} ft/s";
            string lossTxt = isSi
                ? $"{UnitConverter.PsiToBar(pr.FrictionLossPsi):0.000} bar"
                : $"{pr.FrictionLossPsi:0.00} psi";

            string summary = $"[FFHC] Q={flowTxt} | V={velTxt} | dPf={lossTxt} | C={pr.CFactor:0}" +
                             (pr.IsOnCriticalPath ? " | CRITICAL PATH" : string.Empty);

            TrySetString(elem, "FF_HydraulicSummary", summary);
            TrySetString(elem, "Comments", summary);
            TrySetDoubleOrString(elem, "FF_Flow", isSi ? UnitConverter.GpmToLpm(Math.Abs(pr.FlowGpm)) : Math.Abs(pr.FlowGpm));
            TrySetDoubleOrString(elem, "FF_Velocity", isSi ? UnitConverter.FpsToMps(pr.VelocityFps) : pr.VelocityFps);
            TrySetDoubleOrString(elem, "FF_FrictionLoss", isSi ? UnitConverter.PsiToBar(pr.FrictionLossPsi) : pr.FrictionLossPsi);
            TrySetString(elem, "FF_CriticalPath", pr.IsOnCriticalPath ? "YES" : "NO");
            updatedCount++;
        }

        foreach (var nr in result.NodeResults)
        {
            if (!nr.RevitElementId.HasValue) continue;
            var elem = doc.GetElement(new ElementId(nr.RevitElementId.Value));
            if (elem == null) continue;

            string flowTxt = isSi ? $"{UnitConverter.GpmToLpm(nr.FlowGpm):0.0} L/min" : $"{nr.FlowGpm:0.0} gpm";
            string pTxt = isSi ? $"{UnitConverter.PsiToBar(nr.PressurePsi):0.00} bar" : $"{nr.PressurePsi:0.00} psi";
            string tag = nr.IsMostRemoteNode ? " | MOST REMOTE" : (nr.IsInRemoteDemandArea ? " | ACTIVE AREA" : string.Empty);

            string summary = $"[FFHC] {nr.NodeId}: Q={flowTxt} | P={pTxt}{tag}";
            TrySetString(elem, "Comments", summary);
            TrySetDoubleOrString(elem, "FF_Flow", isSi ? UnitConverter.GpmToLpm(nr.FlowGpm) : nr.FlowGpm);
            TrySetDoubleOrString(elem, "FF_Pressure", isSi ? UnitConverter.PsiToBar(nr.PressurePsi) : nr.PressurePsi);
            TrySetString(elem, "FF_MostRemote", nr.IsMostRemoteNode ? "YES" : "NO");
            updatedCount++;
        }

        tx.Commit();
        return updatedCount;
    }

    private static void TrySetString(Element elem, string paramName, string value)
    {
        var p = elem.LookupParameter(paramName);
        if (p != null && !p.IsReadOnly && p.StorageType == StorageType.String)
            p.Set(value);
    }

    private static void TrySetDoubleOrString(Element elem, string paramName, double value)
    {
        var p = elem.LookupParameter(paramName);
        if (p == null || p.IsReadOnly) return;
        if (p.StorageType == StorageType.Double) p.Set(value);
        else if (p.StorageType == StorageType.String) p.Set($"{value:0.00}");
    }
}
