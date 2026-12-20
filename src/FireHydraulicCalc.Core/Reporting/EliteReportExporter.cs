using System.Net;
using System.Text;
using FireHydraulicCalc.Core.Models;
using FireHydraulicCalc.Core.Standards;
using FireHydraulicCalc.Core.Utilities;

namespace FireHydraulicCalc.Core.Reporting;

/// <summary>
/// Exports hydraulic calculation results in formats mirroring Elite Fire reports:
/// - Printable HTML engineering report with embedded NFPA 13 N^1.85 Supply/Demand SVG graph
/// - CSV spreadsheet export for pipe-by-pipe and node-by-node review
/// </summary>
public static class EliteReportExporter
{
    public static string GenerateHtmlReport(HydraulicCalculationResult result, UnitSystem? unitsOverride = null)
    {
        var units = unitsOverride ?? result.Criteria.DisplayUnits;
        bool isSi = units == UnitSystem.SI;

        string fU = isSi ? "L/min" : "gpm";
        string pU = isSi ? "bar" : "psi";
        string lU = isSi ? "m" : "ft";
        string dU = isSi ? "mm" : "in";
        string vU = isSi ? "m/s" : "ft/s";
        string pfU = isSi ? "bar/m" : "psi/ft";
        string areaU = isSi ? "m²" : "ft²";

        double F(double gpm) => isSi ? UnitConverter.GpmToLpm(gpm) : gpm;
        double P(double psi) => isSi ? UnitConverter.PsiToBar(psi) : psi;
        double L(double ft) => isSi ? UnitConverter.FtToMeters(ft) : ft;
        double D(double inch) => isSi ? UnitConverter.InchesToMm(inch) : inch;
        double V(double fps) => isSi ? UnitConverter.FpsToMps(fps) : fps;
        double Pf(double psiPerFt) => isSi ? UnitConverter.PsiToBar(psiPerFt) / UnitConverter.MeterPerFt : psiPerFt;

        var matSpec = PipeMaterialLibrary.GetSpec(result.Criteria.DefaultPipeMaterial);
        var hazardSpec = NfpaCodeDatabase.GetHazardPreset(result.Criteria.HazardClass);
        var sb = new StringBuilder();

        sb.AppendLine("<!DOCTYPE html><html lang='en'><head><meta charset='UTF-8'>");
        sb.AppendLine($"<title>{H(result.ProjectName)} — Fire Hydraulic Report</title>");
        sb.AppendLine("""
<style>
  body { font-family: 'Segoe UI', Arial, sans-serif; color: #1e293b; margin: 24px; background: #fff; font-size: 12px; }
  h1 { color: #b91c1c; margin: 0 0 4px 0; font-size: 20px; letter-spacing: 0.3px; }
  h2 { color: #0f172a; border-bottom: 2px solid #dc2626; padding-bottom: 4px; margin: 22px 0 10px 0; font-size: 14px; }
  .subtitle { color: #475569; margin-bottom: 16px; }
  .kpi-grid { display: grid; grid-template-columns: repeat(4, 1fr); gap: 10px; margin: 14px 0; }
  .kpi { border: 1px solid #cbd5e1; border-left: 4px solid #dc2626; border-radius: 4px; padding: 10px 12px; background: #f8fafc; }
  .kpi .lbl { font-size: 10px; text-transform: uppercase; color: #64748b; font-weight: 600; }
  .kpi .val { font-size: 17px; font-weight: 700; color: #0f172a; margin-top: 2px; }
  .kpi.ok { border-left-color: #16a34a; }
  .kpi.warn { border-left-color: #d97706; }
  table { width: 100%; border-collapse: collapse; margin: 8px 0 14px 0; font-size: 11px; }
  th { background: #1e293b; color: #fff; text-align: left; padding: 6px 7px; font-weight: 600; }
  td { border-bottom: 1px solid #e2e8f0; padding: 5px 7px; }
  tr:nth-child(even) { background: #f8fafc; }
  tr.critical { background: #fef2f2 !important; font-weight: 600; }
  .badge { display: inline-block; padding: 1px 6px; border-radius: 10px; font-size: 10px; font-weight: 600; }
  .b-crit { background: #fee2e2; color: #991b1b; }
  .b-ok { background: #dcfce7; color: #166534; }
  .b-warn { background: #fef3c7; color: #92400e; }
  .b-info { background: #dbeafe; color: #1e40af; }
  .num { text-align: right; font-variant-numeric: tabular-nums; }
  .two-col { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; }
  @media print { body { margin: 10px; } .kpi-grid { page-break-inside: avoid; } }
</style>
""");
        sb.AppendLine("</head><body>");

        // Header
        sb.AppendLine($"<h1>🔥 FIRE PROTECTION HYDRAULIC CALCULATION REPORT</h1>");
        sb.AppendLine($"<div class='subtitle'><strong>Project:</strong> {H(result.ProjectName)} &nbsp;|&nbsp; <strong>Network:</strong> {H(result.NetworkName)} &nbsp;|&nbsp; <strong>Units:</strong> {units} &nbsp;|&nbsp; <strong>Solver:</strong> {H(result.SolverMethodUsed)} ({result.Iterations} iters) &nbsp;|&nbsp; <strong>Date:</strong> {result.CalculatedAtUtc:yyyy-MM-dd HH:mm} UTC</div>");

        // KPI Summary Cards
        string supplyClass = result.CitySupplyAdequate ? "kpi ok" : "kpi warn";
        string supplyLabel = result.CitySupplyAdequate
            ? $"ADEQUATE (+{P(result.PressureSurplusOrDeficitPsi):0.0} {pU})"
            : $"PUMP REQ ({P(result.PressureSurplusOrDeficitPsi):0.0} {pU})";

        sb.AppendLine("<div class='kpi-grid'>");
        sb.AppendLine($"<div class='kpi'><div class='lbl'>Total Demand Flow</div><div class='val'>{F(result.TotalSystemDemandFlowGpm):0.0} {fU}</div></div>");
        sb.AppendLine($"<div class='kpi'><div class='lbl'>Required Source Pressure</div><div class='val'>{P(result.FinalRequiredSourcePressurePsi):0.00} {pU}</div></div>");
        sb.AppendLine($"<div class='kpi'><div class='lbl'>Most Remote Node</div><div class='val'>{H(result.RemoteArea.MostRemoteNodeId)}</div></div>");
        sb.AppendLine($"<div class='{supplyClass}'><div class='lbl'>City Supply Status</div><div class='val'>{supplyLabel}</div></div>");
        sb.AppendLine("</div>");

        // Design Criteria & Breakdown
        sb.AppendLine("<h2>1. NFPA Design Basis & System Summary</h2><div class='two-col'>");
        sb.AppendLine("<table><tr><th colspan='2'>Code & Material Selection</th></tr>");
        sb.AppendLine($"<tr><td>Governing Scenario</td><td>{H(result.GoverningScenario)}</td></tr>");
        sb.AppendLine($"<tr><td>NFPA Hazard Class</td><td>{H(hazardSpec.DisplayName)} ({H(hazardSpec.CodeReference)})</td></tr>");
        sb.AppendLine($"<tr><td>Default Pipe Material</td><td>{H(matSpec.DisplayName)}</td></tr>");
        sb.AppendLine($"<tr><td>Design Density / Area</td><td>{(isSi ? $"{UnitConverter.GpmPerSqFtToMmPerMin(result.Criteria.DesignDensityGpmPerSqFt):0.0} mm/min" : $"{result.Criteria.DesignDensityGpmPerSqFt:0.00} gpm/ft²")} over {(isSi ? UnitConverter.SqFtToSqM(result.RemoteArea.EffectiveDesignAreaSqFt) : result.RemoteArea.EffectiveDesignAreaSqFt):0.0} {areaU}</td></tr>");
        sb.AppendLine($"<tr><td>Most Remote Sprinklers</td><td>{result.RemoteArea.ActiveSprinklerCount} active / {result.RemoteArea.RequiredSprinklerCount} required</td></tr>");
        sb.AppendLine($"<tr><td>Critical Path Eq. Length / Loss</td><td>{L(result.RemoteArea.TotalEquivalentLengthOnCriticalPathFt):0.0} {lU} eq. | {P(result.RemoteArea.TotalFrictionLossOnCriticalPathPsi):0.00} {pU} friction | {P(result.RemoteArea.TotalElevationHeadOnCriticalPathPsi):0.00} {pU} elev</td></tr>");
        sb.AppendLine("</table>");

        sb.AppendLine("<table><tr><th>Demand Component</th><th class='num'>Flow</th><th class='num'>Pressure</th></tr>");
        sb.AppendLine($"<tr><td>Sprinkler Demand (NFPA 13)</td><td class='num'>{F(result.SprinklerFlowGpm):0.0} {fU}</td><td class='num'>{P(result.RemoteArea.RequiredPressureAtRemoteNodePsi):0.00} {pU} (remote)</td></tr>");
        sb.AppendLine($"<tr><td>FHC / Standpipe (NFPA 14)</td><td class='num'>{F(result.InsideHoseFlowGpm):0.0} {fU}</td><td class='num'>{P(result.FhcResult.MinResidualPressurePsi):0.0} {pU} (min)</td></tr>");
        sb.AppendLine($"<tr><td>Fire Hydrant / Outside Hose (NFPA 24)</td><td class='num'>{F(result.OutsideHoseFlowGpm):0.0} {fU}</td><td class='num'>{P(result.HydrantResult.MinResidualPressurePsi):0.0} {pU} (min)</td></tr>");
        sb.AppendLine($"<tr><td>Base Required Source Pressure</td><td class='num'>—</td><td class='num'>{P(result.BaseRequiredSourcePressurePsi):0.00} {pU}</td></tr>");
        sb.AppendLine($"<tr><td>Safety Margin Buffer</td><td class='num'>—</td><td class='num'>+{P(result.SafetyMarginAppliedPsi):0.00} {pU}</td></tr>");
        sb.AppendLine($"<tr class='critical'><td>TOTAL SYSTEM DEMAND</td><td class='num'>{F(result.TotalSystemDemandFlowGpm):0.0} {fU}</td><td class='num'>{P(result.FinalRequiredSourcePressurePsi):0.00} {pU}</td></tr>");
        sb.AppendLine("</table></div>");

        // Embedded N^1.85 SVG Graph
        sb.AppendLine("<h2>2. NFPA 13 N<sup>1.85</sup> Hydraulic Supply vs. Demand Curve</h2>");
        sb.AppendLine(BuildN185SvgChart(result, isSi, fU, pU));

        // Fire Pump & Water Tank Sizing
        var ps = result.PumpSizing;
        sb.AppendLine("<h2>3. Fire Pump & Water Storage Tank Sizing (NFPA 20 / NFPA 22)</h2>");
        sb.AppendLine("<table><tr><th>Standard NFPA 20 Rating</th><th>Rated Head</th><th>Churn (140% max)</th><th>Overload (150% / 65%)</th><th>Est. Power</th><th>Jockey Pump</th><th>Tank Volume</th></tr>");
        sb.AppendLine($"<tr><td><strong>{F(ps.StandardNfpa20RatingGpm):0} {fU}</strong></td>" +
                      $"<td>{P(ps.RatedHeadPsi):0.0} {pU} ({L(ps.RatedHeadFt):0.0} {lU})</td>" +
                      $"<td>&le; {P(ps.MaxChurnHeadPsi):0.0} {pU}</td>" +
                      $"<td>{F(ps.OverloadFlow150Gpm):0} {fU} @ {P(ps.MinOverloadHead65Psi):0.0} {pU}</td>" +
                      $"<td>{ps.BrakeHorsepowerHp:0.0} HP ({ps.MotorPowerKw:0.0} kW)</td>" +
                      $"<td>{F(ps.JockeyPumpFlowGpm):0.0} {fU} @ {P(ps.JockeyPumpHeadPsi):0.0} {pU}</td>" +
                      $"<td>{(isSi ? $"{ps.TankVolumeCubicMeters:0.0} m³" : $"{ps.TankVolumeUsGallons:N0} gal")} ({ps.DurationMinutes} min)</td></tr></table>");

        // Pipe Calculation Summary (Elite Fire style)
        sb.AppendLine("<h2>4. Pipe Segment Hydraulic Summary (Critical Path Highlighted)</h2>");
        sb.AppendLine($"<table><tr><th>Pipe</th><th>From → To</th><th class='num'>Nom ({dU})</th><th class='num'>ID ({dU})</th><th class='num'>C</th><th class='num'>Flow ({fU})</th><th class='num'>Vel ({vU})</th><th class='num'>Len ({lU})</th><th class='num'>Eq ({lU})</th><th class='num'>Tot ({lU})</th><th class='num'>Pf ({pfU})</th><th class='num'>Fric ({pU})</th><th class='num'>Elev ({pU})</th><th class='num'>P1→P2 ({pU})</th><th>Fittings</th></tr>");
        foreach (var pr in result.PipeResults)
        {
            string cls = pr.IsOnCriticalPath ? " class='critical'" : "";
            string flag = pr.IsOnCriticalPath ? " <span class='badge b-crit'>CRIT</span>" : "";
            sb.AppendLine($"<tr{cls}><td>{H(pr.PipeId)}{flag}</td><td>{H(pr.StartNodeId)} → {H(pr.EndNodeId)}</td>" +
                          $"<td class='num'>{D(pr.NominalDiameterIn):0.##}</td><td class='num'>{D(pr.ActualInternalDiameterIn):0.###}</td>" +
                          $"<td class='num'>{pr.CFactor:0}</td><td class='num'>{F(pr.FlowGpm):0.0}</td>" +
                          $"<td class='num'>{V(pr.VelocityFps):0.0}</td><td class='num'>{L(pr.LengthFt):0.0}</td>" +
                          $"<td class='num'>{L(pr.FittingEquivalentLengthFt):0.0}</td><td class='num'>{L(pr.TotalLengthFt):0.0}</td>" +
                          $"<td class='num'>{Pf(pr.FrictionLossPerFt):0.0000}</td><td class='num'>{P(pr.FrictionLossPsi):0.00}</td>" +
                          $"<td class='num'>{P(pr.ElevationLossPsi):0.00}</td><td class='num'>{P(pr.UpstreamPressurePsi):0.0}→{P(pr.DownstreamPressurePsi):0.0}</td>" +
                          $"<td>{H(pr.FittingsSummary)}</td></tr>");
        }
        sb.AppendLine("</table>");

        // Node Summary
        sb.AppendLine("<h2>5. Node Pressure & Discharge Summary</h2>");
        sb.AppendLine($"<table><tr><th>Node</th><th>Type</th><th>Zone</th><th class='num'>Elev ({lU})</th><th class='num'>K-Factor</th><th class='num'>Flow ({fU})</th><th class='num'>Calc P ({pU})</th><th class='num'>Min P ({pU})</th><th>Status</th></tr>");
        foreach (var nr in result.NodeResults)
        {
            string cls = nr.IsMostRemoteNode ? " class='critical'" : "";
            string status = nr.IsMostRemoteNode
                ? "<span class='badge b-crit'>MOST REMOTE</span>"
                : nr.IsInRemoteDemandArea
                    ? (nr.MeetsPressureRequirement ? "<span class='badge b-ok'>ACTIVE OK</span>" : "<span class='badge b-crit'>LOW P</span>")
                    : "<span class='badge b-info'>NON-FLOW</span>";
            string kDisp = nr.NodeType == NodeType.Sprinkler
                ? (isSi ? $"{UnitConverter.KIpToKMetric(nr.KFactor):0.0} (M)" : $"{nr.KFactor:0.0}")
                : "—";

            sb.AppendLine($"<tr{cls}><td>{H(nr.NodeId)}</td><td>{nr.NodeType}</td><td>{H(nr.ZoneName)}</td>" +
                          $"<td class='num'>{L(nr.ElevationFt):0.0}</td><td class='num'>{kDisp}</td>" +
                          $"<td class='num'>{F(nr.FlowGpm):0.0}</td><td class='num'>{P(nr.PressurePsi):0.00}</td>" +
                          $"<td class='num'>{P(nr.MinRequiredPressurePsi):0.00}</td><td>{status}</td></tr>");
        }
        sb.AppendLine("</table>");

        // Diagnostics
        if (result.Diagnostics.Count > 0)
        {
            sb.AppendLine("<h2>6. Engineering Checks & Warnings</h2><table><tr><th>Severity</th><th>Code</th><th>Message</th></tr>");
            foreach (var d in result.Diagnostics)
            {
                string badge = d.Severity switch
                {
                    WarningSeverity.Critical => "b-crit",
                    WarningSeverity.Warning => "b-warn",
                    _ => "b-info"
                };
                sb.AppendLine($"<tr><td><span class='badge {badge}'>{d.Severity}</span></td><td>{H(d.Code)}</td><td>{H(d.Message)}</td></tr>");
            }
            sb.AppendLine("</table>");
        }

        sb.AppendLine("</body></html>");
        return sb.ToString();
    }

    public static string GenerateCsvExport(HydraulicCalculationResult result)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Section,Id,From,To,Type/Material,NominalIn,ActualIdIn,CFactor,FlowGpm,VelocityFps,StraightFt,EqFittingFt,TotalFt,FrictionPsiPerFt,FrictionPsi,ElevPsi,UpstreamPsi,DownstreamPsi,IsCritical,Fittings");

        foreach (var p in result.PipeResults)
        {
            sb.AppendLine(string.Join(",",
                "PIPE", Csv(p.PipeId), Csv(p.StartNodeId), Csv(p.EndNodeId), Csv(p.MaterialName),
                $"{p.NominalDiameterIn:0.##}", $"{p.ActualInternalDiameterIn:0.###}", $"{p.CFactor:0}",
                $"{p.FlowGpm:0.00}", $"{p.VelocityFps:0.00}", $"{p.LengthFt:0.00}", $"{p.FittingEquivalentLengthFt:0.00}",
                $"{p.TotalLengthFt:0.00}", $"{p.FrictionLossPerFt:0.00000}", $"{p.FrictionLossPsi:0.00}",
                $"{p.ElevationLossPsi:0.00}", $"{p.UpstreamPressurePsi:0.00}", $"{p.DownstreamPressurePsi:0.00}",
                p.IsOnCriticalPath ? "YES" : "NO", Csv(p.FittingsSummary)));
        }

        sb.AppendLine();
        sb.AppendLine("Section,NodeId,Label,NodeType,Zone,ElevationFt,KFactor,FlowGpm,PressurePsi,MinRequiredPsi,IsMostRemote,InRemoteArea");
        foreach (var n in result.NodeResults)
        {
            sb.AppendLine(string.Join(",",
                "NODE", Csv(n.NodeId), Csv(n.Label), n.NodeType, Csv(n.ZoneName),
                $"{n.ElevationFt:0.00}", $"{n.KFactor:0.00}", $"{n.FlowGpm:0.00}",
                $"{n.PressurePsi:0.00}", $"{n.MinRequiredPressurePsi:0.00}",
                n.IsMostRemoteNode ? "YES" : "NO", n.IsInRemoteDemandArea ? "YES" : "NO"));
        }

        return sb.ToString();
    }

    private static string BuildN185SvgChart(HydraulicCalculationResult result, bool isSi, string fU, string pU)
    {
        const double w = 720, h = 250, padL = 62, padR = 24, padT = 20, padB = 40;
        double plotW = w - padL - padR;
        double plotH = h - padT - padB;

        double maxFlowIp = Math.Max(result.TotalSystemDemandFlowGpm * 1.25, result.WaterSupply.TestFlowGpm * 1.2);
        if (maxFlowIp < 100) maxFlowIp = 500;
        double maxQ185 = Math.Pow(maxFlowIp, 1.85);

        double maxPressureIp = Math.Max(result.FinalRequiredSourcePressurePsi, result.WaterSupply.StaticPressurePsi) * 1.2;
        if (maxPressureIp < 40) maxPressureIp = 100;

        double X(double flowIp) => padL + Math.Pow(Math.Max(0, flowIp), 1.85) / maxQ185 * plotW;
        double Y(double pIp) => padT + plotH - (Math.Clamp(pIp, 0, maxPressureIp) / maxPressureIp) * plotH;

        var svg = new StringBuilder();
        svg.AppendLine($"<svg viewBox='0 0 {w} {h}' width='100%' style='max-width:760px;border:1px solid #cbd5e1;border-radius:4px;background:#fff;'>");

        // Grid lines
        for (int i = 0; i <= 5; i++)
        {
            double pVal = maxPressureIp * i / 5.0;
            double gy = Y(pVal);
            double dispP = isSi ? UnitConverter.PsiToBar(pVal) : pVal;
            svg.AppendLine($"<line x1='{padL}' y1='{gy:0.0}' x2='{w - padR}' y2='{gy:0.0}' stroke='#e2e8f0' stroke-width='1'/>");
            svg.AppendLine($"<text x='{padL - 8}' y='{gy + 4:0.0}' text-anchor='end' font-size='10' fill='#475569'>{dispP:0.0}</text>");
        }

        // Non-linear Q^1.85 X ticks
        double[] ticksFrac = [0, 0.25, 0.5, 0.75, 1.0];
        foreach (double tf in ticksFrac)
        {
            double fIp = maxFlowIp * tf;
            double gx = X(fIp);
            double dispF = isSi ? UnitConverter.GpmToLpm(fIp) : fIp;
            svg.AppendLine($"<line x1='{gx:0.0}' y1='{padT}' x2='{gx:0.0}' y2='{padT + plotH}' stroke='#f1f5f9' stroke-width='1'/>");
            svg.AppendLine($"<text x='{gx:0.0}' y='{h - 22}' text-anchor='middle' font-size='10' fill='#475569'>{dispF:0}</text>");
        }

        // Axes
        svg.AppendLine($"<line x1='{padL}' y1='{padT}' x2='{padL}' y2='{padT + plotH}' stroke='#334155' stroke-width='1.5'/>");
        svg.AppendLine($"<line x1='{padL}' y1='{padT + plotH}' x2='{w - padR}' y2='{padT + plotH}' stroke='#334155' stroke-width='1.5'/>");

        // City Supply Curve (green)
        if (result.WaterSupply.HasCitySupplyTest)
        {
            var pts = new List<string>();
            for (int i = 0; i <= 30; i++)
            {
                double q = maxFlowIp * i / 30.0;
                pts.Add($"{X(q):0.0},{Y(result.WaterSupply.GetAvailablePressurePsi(q)):0.0}");
            }
            svg.AppendLine($"<polyline points='{string.Join(" ", pts)}' fill='none' stroke='#16a34a' stroke-width='2.5'/>");
        }

        // Demand Line (red) from elevation head at Q=0 to total demand point
        double elev0 = Math.Max(0, result.RemoteArea.TotalElevationHeadOnCriticalPathPsi);
        double dx0 = X(0), dy0 = Y(elev0);
        double dx1 = X(result.TotalSystemDemandFlowGpm), dy1 = Y(result.FinalRequiredSourcePressurePsi);
        svg.AppendLine($"<line x1='{dx0:0.0}' y1='{dy0:0.0}' x2='{dx1:0.0}' y2='{dy1:0.0}' stroke='#dc2626' stroke-width='2.5' stroke-dasharray='6,3'/>");
        svg.AppendLine($"<circle cx='{dx1:0.0}' cy='{dy1:0.0}' r='5' fill='#dc2626'/>");
        double labelF = isSi ? UnitConverter.GpmToLpm(result.TotalSystemDemandFlowGpm) : result.TotalSystemDemandFlowGpm;
        double labelP = isSi ? UnitConverter.PsiToBar(result.FinalRequiredSourcePressurePsi) : result.FinalRequiredSourcePressurePsi;
        svg.AppendLine($"<text x='{dx1:0.0}' y='{Math.Max(14, dy1 - 10):0.0}' text-anchor='middle' font-size='10' font-weight='bold' fill='#991b1b'>Demand: {labelF:0} {fU} @ {labelP:0.0} {pU}</text>");

        // Axis labels & legend
        svg.AppendLine($"<text x='{padL + plotW / 2}' y='{h - 6}' text-anchor='middle' font-size='10' fill='#334155'>Flow Rate ({fU}) — N^1.85 Hydraulic Scale</text>");
        svg.AppendLine($"<text x='14' y='{padT + plotH / 2}' text-anchor='middle' font-size='10' fill='#334155' transform='rotate(-90 14 {padT + plotH / 2})'>Pressure ({pU})</text>");
        svg.AppendLine($"<rect x='{w - 195}' y='12' width='175' height='36' fill='#fff' stroke='#cbd5e1' rx='3'/>");
        svg.AppendLine($"<line x1='{w - 185}' y1='25' x2='{w - 160}' y2='25' stroke='#16a34a' stroke-width='2.5'/>");
        svg.AppendLine($"<text x='{w - 155}' y='28' font-size='10' fill='#1e293b'>City Water Supply</text>");
        svg.AppendLine($"<line x1='{w - 185}' y1='39' x2='{w - 160}' y2='39' stroke='#dc2626' stroke-width='2.5' stroke-dasharray='5,2'/>");
        svg.AppendLine($"<text x='{w - 155}' y='42' font-size='10' fill='#1e293b'>System Demand</text>");
        svg.AppendLine("</svg>");
        return svg.ToString();
    }

    private static string H(string s) => WebUtility.HtmlEncode(s ?? string.Empty);
    private static string Csv(string s) => $"\"{(s ?? string.Empty).Replace("\"", "\"\"")}\"";
}
