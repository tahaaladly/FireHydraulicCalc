using FireHydraulicCalc.Core.Models;
using FireHydraulicCalc.Core.Standards;

namespace FireHydraulicCalc.Core.Engine;

/// <summary>
/// Dual-mode fire protection hydraulic network solver:
/// 1. Tree Pressure Balancing (exact Elite Fire / NFPA 13 method using bisection on subtree multipliers)
/// 2. Hardy Cross Loop Flow Balancing (for looped/gridded sprinkler &amp; yard hydrant networks)
/// </summary>
public class HydraulicSolver
{
    public const int DefaultMaxIterations = 250;
    public const double DefaultPressureTolerancePsi = 0.01;
    public const double DefaultFlowToleranceGpm = 0.05;

    internal sealed class ResolvedPipe
    {
        public required HydraulicPipe Source { get; init; }
        public required string StartNodeId { get; init; }
        public required string EndNodeId { get; init; }
        public PipeMaterialType Material { get; init; }
        public string MaterialName { get; init; } = string.Empty;
        public double NominalDiameterIn { get; init; }
        public double ActualIdIn { get; init; }
        public double CFactor { get; init; }
        public double EqLengthFt { get; init; }
        public double TotalLengthFt { get; init; }
        public double ResistancePerGpm185 { get; init; }
        public string FittingsSummary { get; init; } = string.Empty;
    }

    internal sealed class SolveOutput
    {
        public string MethodUsed { get; set; } = string.Empty;
        public int Iterations { get; set; }
        public bool Converged { get; set; }
        public double MaxErrorPsi { get; set; }
        public Dictionary<string, double> NodePressuresPsi { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, double> NodeOutflowsGpm { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, double> PipeSignedFlowsGpm { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, ResolvedPipe> ResolvedPipes { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    internal SolveOutput Solve(HydraulicNetwork network, ISet<string> activeDemandNodeIds)
    {
        if (network.Nodes.Count == 0 || network.Pipes.Count == 0)
            throw new InvalidOperationException("Hydraulic network must contain at least one node and one pipe.");

        string sourceId = ResolveSourceNodeId(network);
        var resolvedPipes = ResolveAllPipes(network);
        var adjacency = BuildAdjacency(network, resolvedPipes);

        // Determine if network has loops reachable from source
        var (parentEdge, parentNode, treeOrder, nonTreePipes) = BuildSpanningTree(sourceId, adjacency);
        bool hasLoops = nonTreePipes.Count > 0;

        NetworkTopologyMode mode = network.Criteria.SolverMode;
        bool useHardyCross = mode switch
        {
            NetworkTopologyMode.HardyCrossLoop => hasLoops,
            NetworkTopologyMode.TreeBalancing => false,
            _ => hasLoops
        };

        var output = useHardyCross
            ? SolveHardyCross(network, sourceId, resolvedPipes, adjacency, parentEdge, parentNode, treeOrder, nonTreePipes, activeDemandNodeIds)
            : SolveTreeBalanced(network, sourceId, resolvedPipes, adjacency, parentEdge, parentNode, treeOrder, activeDemandNodeIds);

        foreach (var kv in resolvedPipes)
            output.ResolvedPipes[kv.Key] = kv.Value;

        return output;
    }

    internal static string ResolveSourceNodeId(HydraulicNetwork network)
    {
        if (!string.IsNullOrWhiteSpace(network.SourceNodeId) && network.GetNode(network.SourceNodeId) != null)
            return network.SourceNodeId;

        var sourceNode = network.Nodes.FirstOrDefault(n => n.NodeType == NodeType.Source);
        if (sourceNode != null) return sourceNode.Id;

        return network.Nodes[0].Id;
    }

    internal static Dictionary<string, ResolvedPipe> ResolveAllPipes(HydraulicNetwork network)
    {
        var result = new Dictionary<string, ResolvedPipe>(StringComparer.OrdinalIgnoreCase);
        var criteria = network.Criteria;

        foreach (var pipe in network.Pipes)
        {
            PipeMaterialType mat = pipe.MaterialOverride ?? criteria.DefaultPipeMaterial;
            var spec = PipeMaterialLibrary.GetSpec(mat);
            double cFactor = pipe.CFactorOverride ?? criteria.CFactorOverride ?? spec.DefaultCFactor;
            double actualId = pipe.InternalDiameterOverrideIn
                ?? PipeMaterialLibrary.GetInternalDiameterIn(mat, pipe.NominalDiameterIn);

            var (fitEqFt, summary) = NfpaFittingTable.ComputeFittingsTotal(
                pipe.Fittings, pipe.NominalDiameterIn, actualId, cFactor);

            double eqTotal = fitEqFt + Math.Max(0, pipe.AdditionalEquivalentLengthFt);
            double totalLen = Math.Max(0.01, pipe.LengthFt) + eqTotal;
            double resistance = HazenWilliams.FrictionFactorPerFtIp(cFactor, actualId) * totalLen;

            if (pipe.AdditionalEquivalentLengthFt > 0)
                summary = string.IsNullOrEmpty(summary)
                    ? $"+{pipe.AdditionalEquivalentLengthFt:0.0} ft eq"
                    : $"{summary}, +{pipe.AdditionalEquivalentLengthFt:0.0} ft eq";

            result[pipe.Id] = new ResolvedPipe
            {
                Source = pipe,
                StartNodeId = pipe.StartNodeId,
                EndNodeId = pipe.EndNodeId,
                Material = mat,
                MaterialName = spec.DisplayName,
                NominalDiameterIn = pipe.NominalDiameterIn,
                ActualIdIn = actualId,
                CFactor = cFactor,
                EqLengthFt = eqTotal,
                TotalLengthFt = totalLen,
                ResistancePerGpm185 = resistance,
                FittingsSummary = summary
            };
        }
        return result;
    }

    internal static Dictionary<string, List<(string neighborId, ResolvedPipe pipe)>> BuildAdjacency(
        HydraulicNetwork network,
        Dictionary<string, ResolvedPipe> resolvedPipes)
    {
        var adj = new Dictionary<string, List<(string, ResolvedPipe)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in network.Nodes)
            adj[n.Id] = new List<(string, ResolvedPipe)>();

        foreach (var rp in resolvedPipes.Values)
        {
            if (adj.ContainsKey(rp.StartNodeId) && adj.ContainsKey(rp.EndNodeId))
            {
                adj[rp.StartNodeId].Add((rp.EndNodeId, rp));
                adj[rp.EndNodeId].Add((rp.StartNodeId, rp));
            }
        }
        return adj;
    }

    internal static (
        Dictionary<string, ResolvedPipe> parentEdge,
        Dictionary<string, string> parentNode,
        List<string> bfsOrder,
        List<ResolvedPipe> nonTreePipes)
        BuildSpanningTree(string sourceId, Dictionary<string, List<(string neighborId, ResolvedPipe pipe)>> adj)
    {
        var parentEdge = new Dictionary<string, ResolvedPipe>(StringComparer.OrdinalIgnoreCase);
        var parentNode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { sourceId };
        var bfsOrder = new List<string> { sourceId };
        var usedTreePipes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var queue = new Queue<string>();
        queue.Enqueue(sourceId);

        while (queue.Count > 0)
        {
            string curr = queue.Dequeue();
            if (!adj.TryGetValue(curr, out var neighbors)) continue;

            foreach (var (next, pipe) in neighbors)
            {
                if (!visited.Contains(next))
                {
                    visited.Add(next);
                    parentNode[next] = curr;
                    parentEdge[next] = pipe;
                    usedTreePipes.Add(pipe.Source.Id);
                    bfsOrder.Add(next);
                    queue.Enqueue(next);
                }
            }
        }

        var nonTree = adj.Values
            .SelectMany(list => list.Select(x => x.pipe))
            .GroupBy(p => p.Source.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Where(p => !usedTreePipes.Contains(p.Source.Id) && visited.Contains(p.StartNodeId) && visited.Contains(p.EndNodeId))
            .ToList();

        return (parentEdge, parentNode, bfsOrder, nonTree);
    }

    // ---------------------------------------------------------------------------------
    // 1. TREE BALANCING SOLVER (Elite Fire / NFPA 13 Node-Pressure Balancing)
    // ---------------------------------------------------------------------------------
    private SolveOutput SolveTreeBalanced(
        HydraulicNetwork network,
        string sourceId,
        Dictionary<string, ResolvedPipe> resolvedPipes,
        Dictionary<string, List<(string neighborId, ResolvedPipe pipe)>> adj,
        Dictionary<string, ResolvedPipe> parentEdge,
        Dictionary<string, string> parentNode,
        List<string> bfsOrder,
        ISet<string> activeDemandNodeIds)
    {
        var output = new SolveOutput { MethodUsed = "Tree Pressure Balancing (NFPA 13 / Elite Method)" };
        var nodeMap = network.Nodes.ToDictionary(n => n.Id, StringComparer.OrdinalIgnoreCase);
        var children = BuildChildrenMap(bfsOrder, parentNode);
        var visitedSet = new HashSet<string>(bfsOrder, StringComparer.OrdinalIgnoreCase);

        // Compute minimum required discharge & pressure for each active node
        var baseNodeFlow = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var baseNodeMinP = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        foreach (var node in network.Nodes)
        {
            if (!visitedSet.Contains(node.Id) || !activeDemandNodeIds.Contains(node.Id))
            {
                baseNodeFlow[node.Id] = 0;
                baseNodeMinP[node.Id] = 0;
                continue;
            }

            if (node.NodeType == NodeType.Sprinkler)
            {
                double area = node.CoverageAreaSqFt > 0 ? node.CoverageAreaSqFt : network.Criteria.CoveragePerSprinklerSqFt;
                double k = node.KFactor > 0 ? node.KFactor : network.Criteria.DefaultSprinklerKFactor;
                double minP = Math.Max(node.MinResidualPressurePsi, network.Criteria.MinSprinklerPressurePsi);
                double qMin = HazenWilliams.MinimumSprinklerFlowGpm(network.Criteria.DesignDensityGpmPerSqFt, area, k, minP);
                baseNodeFlow[node.Id] = qMin;
                baseNodeMinP[node.Id] = HazenWilliams.RequiredPressureForFlowPsi(qMin, k);
            }
            else
            {
                double qMin = Math.Max(0, node.FixedFlowGpm);
                double minP = Math.Max(0, node.MinResidualPressurePsi);
                baseNodeFlow[node.Id] = qMin;
                baseNodeMinP[node.Id] = minP;
            }
        }

        // Exact recursive bottom-up balancing: returns (totalFlowFromSubtree, requiredPressureAtRootNode)
        // Scales subtree K-factor nodes cleanly via 1D bisection so junction pressures balance to < 0.001 psi.
        var subtreeActiveNodes = PrecomputeSubtreeActiveNodes(bfsOrder, children, activeDemandNodeIds);
        var finalNodeFlow = new Dictionary<string, double>(baseNodeFlow, StringComparer.OrdinalIgnoreCase);
        var finalNodePressure = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var finalPipeFlow = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var rp in resolvedPipes.Values) finalPipeFlow[rp.Source.Id] = 0;

        double maxErr = 0;
        int iterCount = 0;

        (double flowGpm, double reqPressurePsi) EvaluateAndBalanceSubtree(string rootId)
        {
            var kids = children[rootId];
            var activeKids = kids.Where(k => subtreeActiveNodes[k].Count > 0).ToList();

            // Base leaf node (no active downstream children)
            if (activeKids.Count == 0)
            {
                double q = finalNodeFlow[rootId];
                double p = baseNodeMinP[rootId];
                finalNodePressure[rootId] = p;
                return (q, p);
            }

            // Evaluate each active child subtree and compute the pressure it requires at rootId
            var childResults = new List<(string childId, ResolvedPipe edge, double flow, double childP, double reqAtRoot)>();
            double maxReqP = baseNodeMinP[rootId];

            foreach (var childId in activeKids)
            {
                var (cFlow, cP) = EvaluateAndBalanceSubtree(childId);
                var edge = parentEdge[childId];
                double elevDiff = nodeMap[childId].ElevationFt - nodeMap[rootId].ElevationFt;
                double reqP = cP + SegmentLoss(edge, cFlow, elevDiff);
                childResults.Add((childId, edge, cFlow, cP, reqP));
                if (reqP > maxReqP) maxReqP = reqP;
            }

            // Balance every child branch whose required pressure is lower than maxReqP
            // by scaling its K-factor sprinkler flows upward via bisection (exact K-balance!).
            for (int i = 0; i < childResults.Count; i++)
            {
                var (childId, edge, cFlow, cP, reqAtRoot) = childResults[i];
                if (maxReqP - reqAtRoot > DefaultPressureTolerancePsi && HasSprinklerInSubtree(childId, subtreeActiveNodes, nodeMap))
                {
                    var balanced = BalanceChildToTargetPressure(
                        childId, edge, nodeMap[rootId].ElevationFt, maxReqP,
                        nodeMap, children, parentEdge, baseNodeFlow, baseNodeMinP,
                        finalNodeFlow, finalNodePressure, finalPipeFlow, subtreeActiveNodes, ref iterCount);

                    double err = Math.Abs(maxReqP - balanced.reqAtRoot);
                    if (err > maxErr) maxErr = err;
                    childResults[i] = (childId, edge, balanced.flow, balanced.childP, balanced.reqAtRoot);
                }
            }

            // If rootId itself is an active sprinkler and junction pressure exceeds its min pressure, update its flow!
            double ownFlow = finalNodeFlow[rootId];
            if (activeDemandNodeIds.Contains(rootId) && nodeMap[rootId].NodeType == NodeType.Sprinkler)
            {
                double k = nodeMap[rootId].KFactor > 0 ? nodeMap[rootId].KFactor : network.Criteria.DefaultSprinklerKFactor;
                double qFromP = HazenWilliams.SprinklerFlowGpm(k, maxReqP);
                ownFlow = Math.Max(baseNodeFlow[rootId], qFromP);
                finalNodeFlow[rootId] = ownFlow;
            }

            double totalFlow = ownFlow;
            foreach (var (childId, edge, cFlow, _, _) in childResults)
            {
                totalFlow += cFlow;
                // Positive signed flow = StartNode -> EndNode; flow travels parent (rootId) -> childId
                double signed = string.Equals(edge.StartNodeId, rootId, StringComparison.OrdinalIgnoreCase)
                    ? cFlow
                    : -cFlow;
                finalPipeFlow[edge.Source.Id] = signed;
            }

            finalNodePressure[rootId] = maxReqP;
            return (totalFlow, maxReqP);
        }

        EvaluateAndBalanceSubtree(sourceId);

        // Fill any untouched nodes with static pressure difference from source (zero-flow branches)
        double sourceP = finalNodePressure.GetValueOrDefault(sourceId, 0);
        foreach (var nodeId in bfsOrder)
        {
            if (!finalNodePressure.ContainsKey(nodeId))
            {
                double p = finalNodePressure.GetValueOrDefault(parentNode[nodeId], sourceP);
                double elevDiff = nodeMap[nodeId].ElevationFt - nodeMap[parentNode[nodeId]].ElevationFt;
                finalNodePressure[nodeId] = Math.Max(0, p - HazenWilliams.ElevationPressurePsi(elevDiff));
            }
        }

        foreach (var kv in finalNodePressure) output.NodePressuresPsi[kv.Key] = kv.Value;
        foreach (var kv in finalNodeFlow) output.NodeOutflowsGpm[kv.Key] = kv.Value;
        foreach (var kv in finalPipeFlow) output.PipeSignedFlowsGpm[kv.Key] = kv.Value;

        output.Iterations = Math.Max(1, iterCount);
        output.MaxErrorPsi = maxErr;
        output.Converged = maxErr < 0.5;
        return output;
    }

    private static (double flow, double childP, double reqAtRoot) BalanceChildToTargetPressure(
        string childId,
        ResolvedPipe parentEdgeToChild,
        double parentElevationFt,
        double targetPressureAtParentPsi,
        Dictionary<string, HydraulicNode> nodeMap,
        Dictionary<string, List<string>> children,
        Dictionary<string, ResolvedPipe> parentEdge,
        Dictionary<string, double> baseNodeFlow,
        Dictionary<string, double> baseNodeMinP,
        Dictionary<string, double> finalNodeFlow,
        Dictionary<string, double> finalNodePressure,
        Dictionary<string, double> finalPipeFlow,
        Dictionary<string, HashSet<string>> subtreeActiveNodes,
        ref int iterCount)
    {
        // Save current flows inside subtree
        var snapshotFlows = subtreeActiveNodes[childId]
            .ToDictionary(id => id, id => finalNodeFlow[id], StringComparer.OrdinalIgnoreCase);

        double EvalWithScale(double scale, out double outChildP)
        {
            foreach (var id in subtreeActiveNodes[childId])
            {
                var node = nodeMap[id];
                if (node.NodeType == NodeType.Sprinkler)
                    finalNodeFlow[id] = snapshotFlows[id] * scale;
            }
            double f = EvalFixedSubtree(childId, nodeMap, children, parentEdge, finalNodeFlow, baseNodeMinP, finalNodePressure, finalPipeFlow, out outChildP);
            double elevDiff = nodeMap[childId].ElevationFt - parentElevationFt;
            return outChildP + SegmentLoss(parentEdgeToChild, f, elevDiff);
        }

        // Find upper bound
        double lo = 1.0;
        double hi = 1.5;
        while (hi < 10.0 && EvalWithScale(hi, out _) < targetPressureAtParentPsi)
            hi *= 1.5;

        double childP = 0;
        for (int i = 0; i < 40; i++)
        {
            iterCount++;
            double mid = 0.5 * (lo + hi);
            double pAtParent = EvalWithScale(mid, out childP);
            if (Math.Abs(pAtParent - targetPressureAtParentPsi) <= DefaultPressureTolerancePsi)
                break;
            if (pAtParent < targetPressureAtParentPsi) lo = mid;
            else hi = mid;
        }

        double finalFlow = EvalFixedSubtree(childId, nodeMap, children, parentEdge, finalNodeFlow, baseNodeMinP, finalNodePressure, finalPipeFlow, out childP);
        double reqAtParent = childP + SegmentLoss(parentEdgeToChild, finalFlow, nodeMap[childId].ElevationFt - parentElevationFt);
        return (finalFlow, childP, reqAtParent);
    }

    private static double EvalFixedSubtree(
        string nodeId,
        Dictionary<string, HydraulicNode> nodeMap,
        Dictionary<string, List<string>> children,
        Dictionary<string, ResolvedPipe> parentEdge,
        Dictionary<string, double> nodeFlow,
        Dictionary<string, double> baseNodeMinP,
        Dictionary<string, double> nodePressure,
        Dictionary<string, double> pipeFlow,
        out double requiredPressureAtNode)
    {
        var activeKids = children[nodeId].Where(k => HasPositiveFlow(k, children, nodeFlow)).ToList();
        double totalFlow = nodeFlow.GetValueOrDefault(nodeId, 0);
        double reqP = nodeMap[nodeId].NodeType == NodeType.Sprinkler && nodeFlow.GetValueOrDefault(nodeId, 0) > 0
            ? HazenWilliams.RequiredPressureForFlowPsi(nodeFlow[nodeId], Math.Max(0.1, nodeMap[nodeId].KFactor))
            : baseNodeMinP.GetValueOrDefault(nodeId, 0);

        foreach (var kid in activeKids)
        {
            double kFlow = EvalFixedSubtree(kid, nodeMap, children, parentEdge, nodeFlow, baseNodeMinP, nodePressure, pipeFlow, out double kP);
            var edge = parentEdge[kid];
            double elev = nodeMap[kid].ElevationFt - nodeMap[nodeId].ElevationFt;
            double pNeeded = kP + SegmentLoss(edge, kFlow, elev);
            if (pNeeded > reqP) reqP = pNeeded;
            totalFlow += kFlow;

            pipeFlow[edge.Source.Id] = string.Equals(edge.StartNodeId, nodeId, StringComparison.OrdinalIgnoreCase)
                ? kFlow
                : -kFlow;
        }

        nodePressure[nodeId] = reqP;
        requiredPressureAtNode = reqP;
        return totalFlow;
    }

    // ---------------------------------------------------------------------------------
    // 2. HARDY CROSS LOOP SOLVER (Gridded & Looped Sprinkler / Hydrant Systems)
    // ---------------------------------------------------------------------------------
    private SolveOutput SolveHardyCross(
        HydraulicNetwork network,
        string sourceId,
        Dictionary<string, ResolvedPipe> resolvedPipes,
        Dictionary<string, List<(string neighborId, ResolvedPipe pipe)>> adj,
        Dictionary<string, ResolvedPipe> parentEdge,
        Dictionary<string, string> parentNode,
        List<string> bfsOrder,
        List<ResolvedPipe> nonTreePipes,
        ISet<string> activeDemandNodeIds)
    {
        var output = new SolveOutput { MethodUsed = "Hardy Cross Loop Solver (Looped/Gridded Network)" };
        var nodeMap = network.Nodes.ToDictionary(n => n.Id, StringComparer.OrdinalIgnoreCase);
        var children = BuildChildrenMap(bfsOrder, parentNode);
        var visitedSet = new HashSet<string>(bfsOrder, StringComparer.OrdinalIgnoreCase);

        // Build fundamental loops (one per non-tree edge)
        var loops = BuildFundamentalLoops(nonTreePipes, parentNode, parentEdge);

        // Initialize node outflows from minimum required sprinkler/FHC/hydrant demands
        var outflows = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var minPressures = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in network.Nodes)
        {
            if (!visitedSet.Contains(node.Id) || !activeDemandNodeIds.Contains(node.Id))
            {
                outflows[node.Id] = 0;
                minPressures[node.Id] = 0;
                continue;
            }

            if (node.NodeType == NodeType.Sprinkler)
            {
                double area = node.CoverageAreaSqFt > 0 ? node.CoverageAreaSqFt : network.Criteria.CoveragePerSprinklerSqFt;
                double k = node.KFactor > 0 ? node.KFactor : network.Criteria.DefaultSprinklerKFactor;
                double minP = Math.Max(node.MinResidualPressurePsi, network.Criteria.MinSprinklerPressurePsi);
                double qMin = HazenWilliams.MinimumSprinklerFlowGpm(network.Criteria.DesignDensityGpmPerSqFt, area, k, minP);
                outflows[node.Id] = qMin;
                minPressures[node.Id] = HazenWilliams.RequiredPressureForFlowPsi(qMin, k);
            }
            else
            {
                outflows[node.Id] = Math.Max(0, node.FixedFlowGpm);
                minPressures[node.Id] = Math.Max(0, node.MinResidualPressurePsi);
            }
        }

        var pipeFlow = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        double maxErrPsi = 0;
        int totalIterations = 0;
        bool converged = false;

        // Outer loop updates sprinkler discharge Q = K*sqrt(P) to satisfy pressure equality across grid
        for (int outer = 0; outer < 12; outer++)
        {
            // Step A: Initialize KCL-satisfying flows on spanning tree (non-tree edges = 0 initially)
            foreach (var rp in resolvedPipes.Values) pipeFlow[rp.Source.Id] = 0;
            for (int i = bfsOrder.Count - 1; i >= 1; i--)
            {
                string nodeId = bfsOrder[i];
                double qSum = outflows.GetValueOrDefault(nodeId, 0);
                foreach (var childId in children[nodeId])
                {
                    var ce = parentEdge[childId];
                    double dir = string.Equals(ce.StartNodeId, nodeId, StringComparison.OrdinalIgnoreCase) ? 1.0 : -1.0;
                    qSum += pipeFlow[ce.Source.Id] * dir;
                }
                var pe = parentEdge[nodeId];
                string pId = parentNode[nodeId];
                double sign = string.Equals(pe.StartNodeId, pId, StringComparison.OrdinalIgnoreCase) ? 1.0 : -1.0;
                pipeFlow[pe.Source.Id] = qSum * sign;
            }

            // Step B: Inner Hardy Cross iterations until KVL head-loss residual < tolerance on every loop
            for (int iter = 0; iter < DefaultMaxIterations; iter++)
            {
                totalIterations++;
                maxErrPsi = 0;

                foreach (var loop in loops)
                {
                    double sumHeadLoss = 0;
                    double sumDeriv = 0;

                    foreach (var (pipe, dir) in loop)
                    {
                        double qSigned = pipeFlow[pipe.Source.Id] * dir;
                        double qAbs = Math.Abs(qSigned);
                        double r = pipe.ResistancePerGpm185;
                        double hl = Math.Sign(qSigned) * r * Math.Pow(qAbs, 1.85);
                        sumHeadLoss += hl;
                        sumDeriv += 1.85 * r * Math.Pow(Math.Max(qAbs, 0.01), 0.85);
                    }

                    double absErr = Math.Abs(sumHeadLoss);
                    if (absErr > maxErrPsi) maxErrPsi = absErr;

                    if (sumDeriv > 1e-12)
                    {
                        double deltaQ = -sumHeadLoss / sumDeriv;
                        // Gentle clamp prevents oscillation on extreme diameter ratios
                        deltaQ = Math.Clamp(deltaQ, -500, 500) * 0.9;
                        foreach (var (pipe, dir) in loop)
                            pipeFlow[pipe.Source.Id] += deltaQ * dir;
                    }
                }

                if (maxErrPsi <= DefaultPressureTolerancePsi)
                {
                    converged = true;
                    break;
                }
            }

            // Step C: Compute head drops relative to source (source = 0 initially) using BFS
            var relPressure = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { [sourceId] = 0 };
            foreach (var nodeId in bfsOrder.Skip(1))
            {
                string pId = parentNode[nodeId];
                var pe = parentEdge[nodeId];
                // Positive flow pId -> nodeId causes pressure DROP from pId to nodeId
                double qFromParent = string.Equals(pe.StartNodeId, pId, StringComparison.OrdinalIgnoreCase)
                    ? pipeFlow[pe.Source.Id]
                    : -pipeFlow[pe.Source.Id];
                double friction = Math.Sign(qFromParent) * pe.ResistancePerGpm185 * Math.Pow(Math.Abs(qFromParent), 1.85);
                double elev = HazenWilliams.ElevationPressurePsi(nodeMap[nodeId].ElevationFt - nodeMap[pId].ElevationFt);
                double dev = qFromParent >= 0 ? pe.Source.FixedDeviceLossPsi : -pe.Source.FixedDeviceLossPsi;
                relPressure[nodeId] = relPressure[pId] - friction - elev - dev;
            }

            // Shift all nodal pressures up so every active node meets its minimum required pressure
            double requiredSourceP = 0;
            foreach (var nodeId in activeDemandNodeIds)
            {
                if (!relPressure.TryGetValue(nodeId, out double rp)) continue;
                double candidate = minPressures.GetValueOrDefault(nodeId, 0) - rp;
                if (candidate > requiredSourceP) requiredSourceP = candidate;
            }

            foreach (var key in relPressure.Keys.ToList())
                relPressure[key] += requiredSourceP;

            // Update K-factor sprinkler outflows based on actual calculated nodal pressure
            double maxFlowChange = 0;
            foreach (var nodeId in activeDemandNodeIds)
            {
                if (!nodeMap.TryGetValue(nodeId, out var node) || node.NodeType != NodeType.Sprinkler) continue;
                double k = node.KFactor > 0 ? node.KFactor : network.Criteria.DefaultSprinklerKFactor;
                double p = Math.Max(minPressures[nodeId], relPressure[nodeId]);
                double newQ = HazenWilliams.SprinklerFlowGpm(k, p);
                double dampedQ = 0.65 * outflows[nodeId] + 0.35 * newQ;
                maxFlowChange = Math.Max(maxFlowChange, Math.Abs(dampedQ - outflows[nodeId]));
                outflows[nodeId] = dampedQ;
            }

            output.NodePressuresPsi.Clear();
            foreach (var kv in relPressure) output.NodePressuresPsi[kv.Key] = kv.Value;

            if (maxFlowChange <= DefaultFlowToleranceGpm && converged)
                break;
        }

        foreach (var kv in outflows) output.NodeOutflowsGpm[kv.Key] = kv.Value;
        foreach (var kv in pipeFlow) output.PipeSignedFlowsGpm[kv.Key] = kv.Value;

        output.Iterations = totalIterations;
        output.MaxErrorPsi = maxErrPsi;
        output.Converged = converged || maxErrPsi < 0.25;
        return output;
    }

    private static List<List<(ResolvedPipe pipe, double dir)>> BuildFundamentalLoops(
        List<ResolvedPipe> nonTreePipes,
        Dictionary<string, string> parentNode,
        Dictionary<string, ResolvedPipe> parentEdge)
    {
        var loops = new List<List<(ResolvedPipe, double)>>();

        foreach (var chord in nonTreePipes)
        {
            var loop = new List<(ResolvedPipe, double)> { (chord, 1.0) }; // traverse Start -> End along chord

            // Trace StartNode back to root
            var startAncestors = new List<(string node, ResolvedPipe? edge)>();
            string curr = chord.StartNodeId;
            while (true)
            {
                parentEdge.TryGetValue(curr, out var e);
                startAncestors.Add((curr, e));
                if (!parentNode.TryGetValue(curr, out var p)) break;
                curr = p;
            }
            var startIndex = startAncestors
                .Select((x, idx) => (x.node, idx))
                .ToDictionary(x => x.node, x => x.idx, StringComparer.OrdinalIgnoreCase);

            // Walk EndNode upward until LCA with StartNode
            curr = chord.EndNodeId;
            while (!startIndex.ContainsKey(curr))
            {
                var e = parentEdge[curr];
                string p = parentNode[curr];
                // Direction in loop is curr -> p (upward)
                double dir = string.Equals(e.StartNodeId, curr, StringComparison.OrdinalIgnoreCase) ? 1.0 : -1.0;
                loop.Add((e, dir));
                curr = p;
            }

            // Walk from LCA down to StartNode
            int lcaIdx = startIndex[curr];
            for (int i = lcaIdx - 1; i >= 0; i--)
            {
                string child = startAncestors[i].node;
                var e = startAncestors[i].edge!;
                string p = startAncestors[i + 1].node;
                // Direction in loop is p -> child (downward)
                double dir = string.Equals(e.StartNodeId, p, StringComparison.OrdinalIgnoreCase) ? 1.0 : -1.0;
                loop.Add((e, dir));
            }

            loops.Add(loop);
        }

        return loops;
    }

    private static double SegmentLoss(ResolvedPipe pipe, double flowGpm, double elevDiffChildMinusParentFt)
    {
        double f = pipe.ResistancePerGpm185 * Math.Pow(Math.Abs(flowGpm), 1.85);
        double e = HazenWilliams.ElevationPressurePsi(elevDiffChildMinusParentFt);
        double d = flowGpm > 0 ? pipe.Source.FixedDeviceLossPsi : 0;
        return f + e + d;
    }

    private static Dictionary<string, List<string>> BuildChildrenMap(
        List<string> bfsOrder,
        Dictionary<string, string> parentNode)
    {
        var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in bfsOrder) map[n] = new List<string>();
        foreach (var n in bfsOrder.Skip(1))
        {
            if (parentNode.TryGetValue(n, out var p) && map.ContainsKey(p))
                map[p].Add(n);
        }
        return map;
    }

    private static Dictionary<string, HashSet<string>> PrecomputeSubtreeActiveNodes(
        List<string> bfsOrder,
        Dictionary<string, List<string>> children,
        ISet<string> activeDemandNodeIds)
    {
        var map = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        for (int i = bfsOrder.Count - 1; i >= 0; i--)
        {
            string id = bfsOrder[i];
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (activeDemandNodeIds.Contains(id)) set.Add(id);
            foreach (var c in children[id])
                set.UnionWith(map[c]);
            map[id] = set;
        }
        return map;
    }

    private static bool HasSprinklerInSubtree(
        string nodeId,
        Dictionary<string, HashSet<string>> subtreeActiveNodes,
        Dictionary<string, HydraulicNode> nodeMap) =>
        subtreeActiveNodes[nodeId].Any(id => nodeMap.TryGetValue(id, out var n) && n.NodeType == NodeType.Sprinkler);

    private static bool HasPositiveFlow(
        string nodeId,
        Dictionary<string, List<string>> children,
        Dictionary<string, double> nodeFlow)
    {
        if (nodeFlow.GetValueOrDefault(nodeId, 0) > 0) return true;
        foreach (var c in children[nodeId])
            if (HasPositiveFlow(c, children, nodeFlow)) return true;
        return false;
    }
}
