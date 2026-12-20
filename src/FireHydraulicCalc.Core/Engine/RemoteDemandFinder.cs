using FireHydraulicCalc.Core.Models;

namespace FireHydraulicCalc.Core.Engine;

/// <summary>
/// Automatically detects the Most Hydraulically Remote Demand Area and Critical Path
/// across sprinklers, FHC cabinets, landing valves, and fire hydrants.
/// </summary>
public static class RemoteDemandFinder
{
    /// <summary>
    /// Computes the set of active demand nodes representing the most hydraulically demanding area.
    /// Respects manually flagged nodes (`IsActiveInDemand == true`) if any are set; otherwise
    /// automatically ranks all discharge nodes by required hydraulic head (friction + elevation + min pressure).
    /// </summary>
    public static HashSet<string> SelectMostRemoteDemandNodes(
        HydraulicNetwork network,
        out string mostRemoteNodeId)
    {
        string sourceId = HydraulicSolver.ResolveSourceNodeId(network);
        var resolvedPipes = HydraulicSolver.ResolveAllPipes(network);
        var adj = HydraulicSolver.BuildAdjacency(network, resolvedPipes);
        var nodeMap = network.Nodes.ToDictionary(n => n.Id, StringComparer.OrdinalIgnoreCase);

        // Compute shortest-path hydraulic impedance score from source to every node (Dijkstra)
        var scores = ComputeHydraulicDemandScores(sourceId, nodeMap, adj, network.Criteria);

        // Manual override: if user explicitly marked active nodes, honor them
        var manualActive = network.Nodes
            .Where(n => n.IsActiveInDemand && n.NodeType is NodeType.Sprinkler or NodeType.FhcCabinet or NodeType.LandingValve or NodeType.FireHydrant)
            .ToList();

        if (manualActive.Count > 0)
        {
            mostRemoteNodeId = manualActive
                .OrderByDescending(n => scores.GetValueOrDefault(n.Id, 0))
                .First().Id;
            return new HashSet<string>(manualActive.Select(n => n.Id), StringComparer.OrdinalIgnoreCase);
        }

        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sprinklers = network.Nodes.Where(n => n.NodeType == NodeType.Sprinkler && scores.ContainsKey(n.Id)).ToList();

        if (sprinklers.Count > 0 && network.Criteria.PrimaryCode is NfpaCode.Nfpa13_Sprinkler or NfpaCode.Combined_Nfpa13_14_24)
        {
            double effectiveArea = network.Criteria.DesignAreaSqFt;
            if (network.Criteria.ApplyDrySystemAreaIncrease)
                effectiveArea *= 1.30;
            if (network.Criteria.ApplyQuickResponseReduction)
                effectiveArea *= 0.60; // conservative bounded reduction illustration

            double cov = Math.Max(1.0, network.Criteria.CoveragePerSprinklerSqFt);
            int requiredCount = Math.Max(1, (int)Math.Ceiling(effectiveArea / cov));

            // Pick the single most remote sprinkler as seed
            var seed = sprinklers.OrderByDescending(n => scores[n.Id]).First();

            // Cluster nearest sprinklers to the seed (by 2D/3D spatial distance, tie-break by score)
            var cluster = sprinklers
                .OrderBy(n => DistanceSq(n, seed))
                .ThenByDescending(n => scores[n.Id])
                .Take(Math.Min(requiredCount, sprinklers.Count));

            foreach (var s in cluster)
                selected.Add(s.Id);
        }

        // Also select the most remote FHC/Standpipe node if standpipe mode is active
        var fhcNodes = network.Nodes
            .Where(n => n.NodeType is NodeType.FhcCabinet or NodeType.LandingValve && scores.ContainsKey(n.Id))
            .ToList();
        if (fhcNodes.Count > 0 && network.Criteria.IncludeFhcStandpipe)
        {
            int count = Math.Clamp(network.Criteria.NumberOfStandpipes, 1, fhcNodes.Count);
            foreach (var fhc in fhcNodes.OrderByDescending(n => scores[n.Id]).Take(count))
                selected.Add(fhc.Id);
        }

        // Also select the most remote hydrant node(s) if hydrant mode is active
        var hydrants = network.Nodes
            .Where(n => n.NodeType == NodeType.FireHydrant && scores.ContainsKey(n.Id))
            .ToList();
        if (hydrants.Count > 0 && network.Criteria.IncludeFireHydrant)
        {
            int count = Math.Clamp(network.Criteria.NumberOfFlowingHydrants, 1, hydrants.Count);
            foreach (var hyd in hydrants.OrderByDescending(n => scores[n.Id]).Take(count))
                selected.Add(hyd.Id);
        }

        // Fallback: if nothing selected, pick the highest-scoring non-source node
        if (selected.Count == 0)
        {
            var fallback = network.Nodes
                .Where(n => !string.Equals(n.Id, sourceId, StringComparison.OrdinalIgnoreCase) && scores.ContainsKey(n.Id))
                .OrderByDescending(n => scores[n.Id])
                .FirstOrDefault();
            if (fallback != null)
                selected.Add(fallback.Id);
        }

        mostRemoteNodeId = selected.Count > 0
            ? selected.OrderByDescending(id => scores.GetValueOrDefault(id, 0)).First()
            : sourceId;

        return selected;
    }

    /// <summary>
    /// Traces the critical path (nodes + pipes) from source node to the most remote demand node
    /// following actual solved pressure drop directions.
    /// </summary>
    public static (List<string> nodeIds, List<string> pipeIds) TraceCriticalPath(
        string sourceId,
        string mostRemoteNodeId,
        HydraulicNetwork network,
        IReadOnlyDictionary<string, double> pipeSignedFlowsGpm)
    {
        if (string.Equals(sourceId, mostRemoteNodeId, StringComparison.OrdinalIgnoreCase))
            return ([sourceId], []);

        var adj = new Dictionary<string, List<(string neighbor, string pipeId)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in network.Nodes) adj[n.Id] = new();
        foreach (var p in network.Pipes)
        {
            if (adj.ContainsKey(p.StartNodeId) && adj.ContainsKey(p.EndNodeId))
            {
                adj[p.StartNodeId].Add((p.EndNodeId, p.Id));
                adj[p.EndNodeId].Add((p.StartNodeId, p.Id));
            }
        }

        // Shortest path by hydraulic resistance weighted by flow
        var prevNode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var prevPipe = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var dist = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { [sourceId] = 0 };
        var pq = new PriorityQueue<string, double>();
        pq.Enqueue(sourceId, 0);

        while (pq.Count > 0)
        {
            string u = pq.Dequeue();
            if (string.Equals(u, mostRemoteNodeId, StringComparison.OrdinalIgnoreCase))
                break;

            foreach (var (v, pipeId) in adj[u])
            {
                var pipe = network.GetPipe(pipeId)!;
                double q = Math.Abs(pipeSignedFlowsGpm.GetValueOrDefault(pipeId, 0));
                double weight = pipe.LengthFt / Math.Max(0.5, Math.Pow(pipe.NominalDiameterIn, 2.0)) * (q > 0.1 ? 1.0 : 5.0);
                double cand = dist[u] + weight;
                if (cand < dist.GetValueOrDefault(v, double.MaxValue))
                {
                    dist[v] = cand;
                    prevNode[v] = u;
                    prevPipe[v] = pipeId;
                    pq.Enqueue(v, cand);
                }
            }
        }

        var pathNodes = new List<string>();
        var pathPipes = new List<string>();
        if (!dist.ContainsKey(mostRemoteNodeId))
            return (pathNodes, pathPipes);

        string curr = mostRemoteNodeId;
        pathNodes.Add(curr);
        while (!string.Equals(curr, sourceId, StringComparison.OrdinalIgnoreCase) && prevNode.TryGetValue(curr, out var p))
        {
            pathPipes.Add(prevPipe[curr]);
            pathNodes.Add(p);
            curr = p;
        }
        pathNodes.Reverse();
        pathPipes.Reverse();
        return (pathNodes, pathPipes);
    }

    private static Dictionary<string, double> ComputeHydraulicDemandScores(
        string sourceId,
        Dictionary<string, HydraulicNode> nodeMap,
        Dictionary<string, List<(string neighborId, HydraulicSolver.ResolvedPipe pipe)>> adj,
        DesignCriteria criteria)
    {
        // Dijkstra using path friction proxy (nominal flow = 20 gpm for sprinklers, FixedFlow for hose/hydrants)
        var pathImpedance = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { [sourceId] = 0 };
        var pq = new PriorityQueue<string, double>();
        pq.Enqueue(sourceId, 0);

        while (pq.Count > 0)
        {
            string u = pq.Dequeue();
            double du = pathImpedance[u];
            if (!adj.TryGetValue(u, out var neighbors)) continue;

            foreach (var (v, rp) in neighbors)
            {
                // Equivalent hydraulic resistance index at reference 50 gpm flow
                double fLoss = rp.ResistancePerGpm185 * Math.Pow(50.0, 1.85);
                double elev = HazenWilliams.ElevationPressurePsi(nodeMap[v].ElevationFt - nodeMap[u].ElevationFt);
                double step = Math.Max(0.01, fLoss + Math.Max(0, elev) + rp.Source.FixedDeviceLossPsi);
                double cand = du + step;
                if (cand < pathImpedance.GetValueOrDefault(v, double.MaxValue))
                {
                    pathImpedance[v] = cand;
                    pq.Enqueue(v, cand);
                }
            }
        }

        // Total demand score = path impedance + static elevation above source + minimum node pressure requirement
        double srcElev = nodeMap.TryGetValue(sourceId, out var src) ? src.ElevationFt : 0;
        var scores = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, imp) in pathImpedance)
        {
            var node = nodeMap[id];
            double minP = node.NodeType == NodeType.Sprinkler
                ? Math.Max(node.MinResidualPressurePsi, criteria.MinSprinklerPressurePsi)
                : node.MinResidualPressurePsi;
            double elevHead = HazenWilliams.ElevationPressurePsi(node.ElevationFt - srcElev);
            scores[id] = imp + elevHead + minP;
        }
        return scores;
    }

    private static double DistanceSq(HydraulicNode a, HydraulicNode b)
    {
        double dx = a.XFt - b.XFt;
        double dy = a.YFt - b.YFt;
        double dz = a.ElevationFt - b.ElevationFt;
        return dx * dx + dy * dy + dz * dz * 4.0; // bias strongly toward same floor/level
    }
}
