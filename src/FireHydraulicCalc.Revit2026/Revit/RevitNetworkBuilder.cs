using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using FireHydraulicCalc.Core.Models;
using FireHydraulicCalc.Core.Standards;

namespace FireHydraulicCalc.Revit2026.Revit;

/// <summary>
/// Extracts a connected hydraulic network graph from the active Revit 2026 document.
/// Inspects PipeCurves, Sprinklers, FHC cabinets, Landing Valves, Fire Hydrants, Pumps,
/// and counts connected PipeFittings / Valves for NFPA 13 equivalent length calculation.
/// </summary>
public class RevitNetworkBuilder
{
    public sealed class ExtractionReport
    {
        public HydraulicNetwork Network { get; init; } = new();
        public int PipesExtracted { get; set; }
        public int SprinklersExtracted { get; set; }
        public int FhcExtracted { get; set; }
        public int HydrantsExtracted { get; set; }
        public int FittingsMapped { get; set; }
        public List<string> Notes { get; } = new();
    }

    public ExtractionReport BuildFromActiveDocument(Document doc, DesignCriteria baseCriteria, bool selectedElementsOnly = false, ICollection<ElementId>? selectionIds = null)
    {
        var report = new ExtractionReport
        {
            Network = new HydraulicNetwork
            {
                Name = $"Revit Model — {doc.Title}",
                Criteria = baseCriteria
            }
        };

        var pipeFilter = selectedElementsOnly && selectionIds is { Count: > 0 }
            ? new FilteredElementCollector(doc, selectionIds)
            : new FilteredElementCollector(doc);

        var pipes = pipeFilter
            .OfClass(typeof(Pipe))
            .WhereElementIsNotElementType()
            .Cast<Pipe>()
            .Where(IsFireProtectionPipe)
            .ToList();

        if (pipes.Count == 0)
        {
            // Fallback: accept all Pipe elements if system classification isn't explicitly set to FireProtect*
            var allPipeCollector = selectedElementsOnly && selectionIds is { Count: > 0 }
                ? new FilteredElementCollector(doc, selectionIds)
                : new FilteredElementCollector(doc);
            pipes = allPipeCollector.OfClass(typeof(Pipe)).WhereElementIsNotElementType().Cast<Pipe>().ToList();
            if (pipes.Count > 0)
                report.Notes.Add("No pipes had Fire Protection system classification; extracted all MEP pipes in scope.");
        }

        if (pipes.Count == 0)
        {
            report.Notes.Add("No pipes found in the active Revit view/selection. Load a sample network or model piping first.");
            return report;
        }

        // Spatial endpoint hashing (rounds XYZ in feet to 0.15 ft grid to merge connected junctions cleanly)
        var coordToNodeId = new Dictionary<string, string>(StringComparer.Ordinal);
        var nodesById = new Dictionary<string, HydraulicNode>(StringComparer.OrdinalIgnoreCase);
        int nodeSeq = 1;
        int pipeSeq = 1;

        string GetOrCreateJunction(XYZ pt, string? preferredZone = null)
        {
            string key = $"{Math.Round(pt.X / 0.15):0},{Math.Round(pt.Y / 0.15):0},{Math.Round(pt.Z / 0.15):0}";
            if (coordToNodeId.TryGetValue(key, out var existingId))
                return existingId;

            string id = $"N{nodeSeq++}";
            coordToNodeId[key] = id;
            var node = new HydraulicNode
            {
                Id = id,
                Label = $"Junction {id}",
                NodeType = NodeType.Junction,
                ElevationFt = pt.Z,
                XFt = pt.X,
                YFt = pt.Y,
                ZoneName = preferredZone ?? ResolveLevelName(doc, pt.Z)
            };
            nodesById[id] = node;
            report.Network.Nodes.Add(node);
            return id;
        }

        // Map pipes and record Revit ElementIds
        foreach (var pipe in pipes)
        {
            if (pipe.Location is not LocationCurve locCurve || locCurve.Curve == null)
                continue;

            XYZ p0 = locCurve.Curve.GetEndPoint(0);
            XYZ p1 = locCurve.Curve.GetEndPoint(1);
            double lengthFt = locCurve.Curve.Length; // Revit internal unit = feet!
            if (lengthFt < 0.05) continue;

            double diaFt = pipe.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM)?.AsDouble() ?? (2.0 / 12.0);
            double nominalIn = PipeMaterialLibrary.SnapToNearestNominalSize(diaFt * 12.0);

            string startId = GetOrCreateJunction(p0);
            string endId = GetOrCreateJunction(p1);
            if (string.Equals(startId, endId, StringComparison.OrdinalIgnoreCase))
                continue;

            var hPipe = new HydraulicPipe
            {
                Id = $"P{pipeSeq++}",
                Label = pipe.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() is { Length: > 0 } mark
                    ? mark
                    : $"Pipe {pipe.Id.Value}",
                StartNodeId = startId,
                EndNodeId = endId,
                RevitElementId = pipe.Id.Value,
                NominalDiameterIn = nominalIn,
                LengthFt = lengthFt,
                PipeRole = pipe.PipeType?.Name ?? "Pipe"
            };

            // Detect fittings/valves directly connected at pipe ends via ConnectorManager
            MapConnectedFittings(pipe, hPipe, report);

            report.Network.Pipes.Add(hPipe);
            report.PipesExtracted++;
        }

        // Attach Fire Fighting Devices (Sprinklers, FHC, Landing Valves, Fire Hydrants, Pumps)
        AttachDevices(doc, BuiltInCategory.OST_Sprinklers, NodeType.Sprinkler, coordToNodeId, nodesById, baseCriteria, report);
        AttachDevices(doc, BuiltInCategory.OST_PipeAccessory, null, coordToNodeId, nodesById, baseCriteria, report);
        AttachDevices(doc, BuiltInCategory.OST_PlumbingFixtures, null, coordToNodeId, nodesById, baseCriteria, report);
        AttachDevices(doc, BuiltInCategory.OST_MechanicalEquipment, null, coordToNodeId, nodesById, baseCriteria, report);

        // Select source node: prefer explicit Pump/Source, else lowest-elevation largest-diameter connected node
        var sourceNode = report.Network.Nodes.FirstOrDefault(n => n.NodeType == NodeType.Source);
        if (sourceNode == null && report.Network.Nodes.Count > 0)
        {
            var largestPipe = report.Network.Pipes
                .OrderByDescending(p => p.NominalDiameterIn)
                .ThenBy(p => Math.Min(nodesById[p.StartNodeId].ElevationFt, nodesById[p.EndNodeId].ElevationFt))
                .FirstOrDefault();

            if (largestPipe != null)
            {
                var nA = nodesById[largestPipe.StartNodeId];
                var nB = nodesById[largestPipe.EndNodeId];
                sourceNode = nA.ElevationFt <= nB.ElevationFt ? nA : nB;
            }
            else
            {
                sourceNode = report.Network.Nodes.OrderBy(n => n.ElevationFt).First();
            }

            sourceNode.NodeType = NodeType.Source;
            sourceNode.Label = $"Source ({sourceNode.Id})";
            report.Notes.Add($"Auto-selected lowest largest-main node '{sourceNode.Id}' as water supply source. You may change it in the Network tab.");
        }

        if (sourceNode != null)
            report.Network.SourceNodeId = sourceNode.Id;

        return report;
    }

    private static bool IsFireProtectionPipe(Pipe pipe)
    {
        var sysParam = pipe.get_Parameter(BuiltInParameter.RBS_SYSTEM_CLASSIFICATION_PARAM)?.AsString() ?? string.Empty;
        var sysName = pipe.get_Parameter(BuiltInParameter.RBS_SYSTEM_NAME_PARAM)?.AsString() ?? string.Empty;
        string combined = $"{sysParam} {sysName}";
        return combined.Contains("Fire", StringComparison.OrdinalIgnoreCase)
               || combined.Contains("Sprink", StringComparison.OrdinalIgnoreCase)
               || combined.Contains("Standpipe", StringComparison.OrdinalIgnoreCase)
               || combined.Contains("Hydrant", StringComparison.OrdinalIgnoreCase)
               || combined.Contains("FHC", StringComparison.OrdinalIgnoreCase);
    }

    private static void MapConnectedFittings(Pipe pipe, HydraulicPipe hPipe, ExtractionReport report)
    {
        var connectors = pipe.ConnectorManager?.Connectors;
        if (connectors == null) return;

        var seenFittingIds = new HashSet<long>();
        foreach (Connector conn in connectors)
        {
            if (!conn.IsConnected) continue;
            foreach (Connector refConn in conn.AllRefs)
            {
                if (refConn.Owner is not FamilyInstance fi) continue;
                long fid = fi.Id.Value;
                if (fid == pipe.Id.Value || !seenFittingIds.Add(fid)) continue;

                long catId = fi.Category?.Id.Value ?? -1;
                if (catId != (long)BuiltInCategory.OST_PipeFitting &&
                    catId != (long)BuiltInCategory.OST_PipeAccessory)
                    continue;

                FittingType? mapped = ClassifyFitting(fi);
                if (mapped.HasValue)
                {
                    var existing = hPipe.Fittings.FirstOrDefault(f => f.Type == mapped.Value);
                    if (existing != null) existing.Quantity++;
                    else hPipe.Fittings.Add(new FittingEntry { Type = mapped.Value, Quantity = 1 });

                    hPipe.RevitFittingElementIds.Add(fid);
                    report.FittingsMapped++;
                }
            }
        }
    }

    private static FittingType? ClassifyFitting(FamilyInstance fi)
    {
        string name = $"{fi.Symbol?.FamilyName} {fi.Name}".ToLowerInvariant();
        if (name.Contains("45")) return FittingType.Elbow45;
        if (name.Contains("long") && name.Contains("elbow")) return FittingType.Elbow90LongTurn;
        if (name.Contains("elbow") || name.Contains("bend")) return FittingType.Elbow90Standard;
        if (name.Contains("tee") || name.Contains("cross")) return FittingType.TeeOrCrossFlowTurn;
        if (name.Contains("alarm")) return FittingType.AlarmCheckValve;
        if (name.Contains("deluge") || name.Contains("dry")) return FittingType.DelugeOrDryValve;
        if (name.Contains("check") || name.Contains("nrv")) return FittingType.SwingCheckValve;
        if (name.Contains("butterfly") || name.Contains("bfv")) return FittingType.ButterflyValve;
        if (name.Contains("gate") || name.Contains("os&y") || name.Contains("osy")) return FittingType.GateValve;
        if (name.Contains("globe")) return FittingType.GlobeValve;
        if (name.Contains("reduc") || name.Contains("transition")) return FittingType.ReducerOrExpansion;
        return null;
    }

    private static void AttachDevices(
        Document doc,
        BuiltInCategory category,
        NodeType? forcedType,
        Dictionary<string, string> coordToNodeId,
        Dictionary<string, HydraulicNode> nodesById,
        DesignCriteria criteria,
        ExtractionReport report)
    {
        var elements = new FilteredElementCollector(doc)
            .OfCategory(category)
            .WhereElementIsNotElementType()
            .OfType<FamilyInstance>();

        foreach (var fi in elements)
        {
            if (fi.Location is not LocationPoint lp) continue;
            string name = $"{fi.Symbol?.FamilyName} {fi.Name}";
            NodeType? nodeType = forcedType ?? ClassifyDeviceByName(name);
            if (!nodeType.HasValue) continue;

            // Find closest network node within 3 ft tolerance (matches riser/branch drop connection)
            HydraulicNode? match = FindNearestNode(lp.Point, nodesById.Values, 3.0);
            if (match == null) continue;

            match.NodeType = nodeType.Value;
            match.RevitElementId = fi.Id.Value;
            match.Label = string.IsNullOrWhiteSpace(fi.Name) ? $"{nodeType} ({fi.Id.Value})" : $"{nodeType}: {fi.Name}";

            switch (nodeType.Value)
            {
                case NodeType.Sprinkler:
                    match.KFactor = ReadCustomDoubleParam(fi, ["K-Factor", "KFactor", "K Factor"], criteria.DefaultSprinklerKFactor);
                    match.CoverageAreaSqFt = criteria.CoveragePerSprinklerSqFt;
                    match.MinResidualPressurePsi = criteria.MinSprinklerPressurePsi;
                    report.SprinklersExtracted++;
                    break;

                case NodeType.FhcCabinet:
                case NodeType.LandingValve:
                    var spPreset = NfpaCodeDatabase.GetStandpipePreset(criteria.StandpipeClass);
                    match.FixedFlowGpm = spPreset.FirstRiserFlowGpm > 0 ? Math.Min(250, spPreset.FirstRiserFlowGpm) : 100;
                    match.MinResidualPressurePsi = criteria.FhcMinResidualPressurePsi > 0
                        ? criteria.FhcMinResidualPressurePsi
                        : (spPreset.MinResidualPressurePsi > 0 ? spPreset.MinResidualPressurePsi : 100);
                    report.FhcExtracted++;
                    break;

                case NodeType.FireHydrant:
                    match.FixedFlowGpm = criteria.FlowPerHydrantGpm > 0 ? criteria.FlowPerHydrantGpm : 250;
                    match.MinResidualPressurePsi = criteria.HydrantMinResidualPressurePsi > 0 ? criteria.HydrantMinResidualPressurePsi : 20;
                    report.HydrantsExtracted++;
                    break;
            }
        }
    }

    private static NodeType? ClassifyDeviceByName(string name)
    {
        string lower = name.ToLowerInvariant();
        if (lower.Contains("fire pump") || lower.Contains("jockey") || lower.Contains("pump"))
            return NodeType.Source;
        if (lower.Contains("hydrant"))
            return NodeType.FireHydrant;
        if (lower.Contains("fhc") || lower.Contains("hose cabinet") || lower.Contains("hose reel") || lower.Contains("fire hose"))
            return NodeType.FhcCabinet;
        if (lower.Contains("landing valve") || lower.Contains("standpipe") || lower.Contains("hose valve"))
            return NodeType.LandingValve;
        if (lower.Contains("breeching") || lower.Contains("fdc") || lower.Contains("siamese"))
            return NodeType.BreechingInlet;
        return null;
    }

    private static HydraulicNode? FindNearestNode(XYZ point, IEnumerable<HydraulicNode> nodes, double maxDistFt)
    {
        HydraulicNode? best = null;
        double bestDistSq = maxDistFt * maxDistFt;
        foreach (var n in nodes)
        {
            double dx = n.XFt - point.X;
            double dy = n.YFt - point.Y;
            double dz = n.ElevationFt - point.Z;
            double dSq = dx * dx + dy * dy + dz * dz;
            if (dSq <= bestDistSq)
            {
                bestDistSq = dSq;
                best = n;
            }
        }
        return best;
    }

    private static double ReadCustomDoubleParam(FamilyInstance fi, string[] paramNames, double fallback)
    {
        foreach (var name in paramNames)
        {
            var p = fi.LookupParameter(name) ?? fi.Symbol?.LookupParameter(name);
            if (p != null && p.HasValue && p.StorageType == StorageType.Double)
            {
                double val = p.AsDouble();
                if (val > 0.1 && val < 100) return val;
            }
        }
        return fallback;
    }

    private static string ResolveLevelName(Document doc, double zFt)
    {
        var level = new FilteredElementCollector(doc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .OrderBy(l => Math.Abs(l.Elevation - zFt))
            .FirstOrDefault();
        return level?.Name ?? $"Elev {zFt:0.0} ft";
    }
}
