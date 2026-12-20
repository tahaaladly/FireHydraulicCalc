using FireHydraulicCalc.Core.Models;
using FireHydraulicCalc.Core.Standards;
using FireHydraulicCalc.Core.Utilities;

namespace FireHydraulicCalc.Core.Engine;

/// <summary>
/// High-level orchestrator performing complete NFPA 13 / 14 / 24 / 20 fire protection
/// hydraulic demand calculations, water supply verification, and fire pump sizing.
/// </summary>
public class DemandCalculator
{
    private readonly HydraulicSolver _solver = new();

    public HydraulicCalculationResult Calculate(HydraulicNetwork network)
    {
        var criteria = network.Criteria;
        var diagnostics = new List<DiagnosticMessage>();

        string sourceId = HydraulicSolver.ResolveSourceNodeId(network);
        var activeNodeIds = RemoteDemandFinder.SelectMostRemoteDemandNodes(network, out string mostRemoteNodeId);
        var solve = _solver.Solve(network, activeNodeIds);

        var (critNodes, critPipes) = RemoteDemandFinder.TraceCriticalPath(
            sourceId, mostRemoteNodeId, network, solve.PipeSignedFlowsGpm);
        var critPipeSet = new HashSet<string>(critPipes, StringComparer.OrdinalIgnoreCase);

        // Build detailed PipeResults
        var pipeResults = new List<PipeResult>();
        double critFriction = 0, critElev = 0, critEqLen = 0;

        foreach (var pipe in network.Pipes)
        {
            var rp = solve.ResolvedPipes[pipe.Id];
            double qSigned = solve.PipeSignedFlowsGpm.GetValueOrDefault(pipe.Id, 0);
            double qAbs = Math.Abs(qSigned);

            string upNode = qSigned >= 0 ? pipe.StartNodeId : pipe.EndNodeId;
            string downNode = qSigned >= 0 ? pipe.EndNodeId : pipe.StartNodeId;
            double upP = solve.NodePressuresPsi.GetValueOrDefault(upNode, 0);
            double downP = solve.NodePressuresPsi.GetValueOrDefault(downNode, 0);

            double upElev = network.GetNode(upNode)?.ElevationFt ?? 0;
            double downElev = network.GetNode(downNode)?.ElevationFt ?? 0;
            double elevLoss = HazenWilliams.ElevationPressurePsi(downElev - upElev);
            double fPerFt = HazenWilliams.FrictionLossPerFtIp(qAbs, rp.CFactor, rp.ActualIdIn);
            double fTotal = fPerFt * rp.TotalLengthFt;
            double vel = HazenWilliams.VelocityFps(qAbs, rp.ActualIdIn);
            double vp = HazenWilliams.VelocityPressurePsi(qAbs, rp.ActualIdIn);
            double fixedLoss = qAbs > 0 ? pipe.FixedDeviceLossPsi : 0;
            bool isCrit = critPipeSet.Contains(pipe.Id);

            if (isCrit)
            {
                critFriction += fTotal;
                critElev += elevLoss;
                critEqLen += rp.EqLengthFt;
            }

            if (vel > 32.0)
            {
                diagnostics.Add(new DiagnosticMessage
                {
                    Severity = WarningSeverity.Critical,
                    Code = "VEL-MAX",
                    Message = $"Pipe {pipe.Id} ({pipe.NominalDiameterIn:0.##}\") velocity is {vel:0.0} ft/s ({UnitConverter.FpsToMps(vel):0.0} m/s) — exceeds 32 ft/s limit. Increase pipe diameter.",
                    RelatedElementId = pipe.Id
                });
            }
            else if (vel > 20.0)
            {
                diagnostics.Add(new DiagnosticMessage
                {
                    Severity = WarningSeverity.Warning,
                    Code = "VEL-HIGH",
                    Message = $"Pipe {pipe.Id} ({pipe.NominalDiameterIn:0.##}\") velocity is {vel:0.0} ft/s ({UnitConverter.FpsToMps(vel):0.0} m/s) — above recommended 20 ft/s practice.",
                    RelatedElementId = pipe.Id
                });
            }

            pipeResults.Add(new PipeResult
            {
                PipeId = pipe.Id,
                Label = pipe.Label,
                StartNodeId = pipe.StartNodeId,
                EndNodeId = pipe.EndNodeId,
                RevitElementId = pipe.RevitElementId,
                RevitFittingElementIds = new List<long>(pipe.RevitFittingElementIds),
                Material = rp.Material,
                MaterialName = rp.MaterialName,
                NominalDiameterIn = rp.NominalDiameterIn,
                ActualInternalDiameterIn = rp.ActualIdIn,
                CFactor = rp.CFactor,
                FlowGpm = qSigned,
                VelocityFps = vel,
                VelocityPressurePsi = vp,
                LengthFt = pipe.LengthFt,
                FittingEquivalentLengthFt = rp.EqLengthFt,
                TotalLengthFt = rp.TotalLengthFt,
                FrictionLossPerFt = fPerFt,
                FrictionLossPsi = fTotal,
                ElevationLossPsi = elevLoss,
                FixedLossPsi = fixedLoss,
                TotalLossPsi = fTotal + elevLoss + fixedLoss,
                UpstreamPressurePsi = upP,
                DownstreamPressurePsi = downP,
                IsOnCriticalPath = isCrit,
                FittingsSummary = rp.FittingsSummary
            });
        }

        // Build detailed NodeResults
        var nodeResults = new List<NodeResult>();
        double sprinklerFlowTotal = 0;
        int activeSprinklerCount = 0;

        foreach (var node in network.Nodes)
        {
            double p = solve.NodePressuresPsi.GetValueOrDefault(node.Id, 0);
            double q = solve.NodeOutflowsGpm.GetValueOrDefault(node.Id, 0);
            bool isActive = activeNodeIds.Contains(node.Id);
            double cov = node.CoverageAreaSqFt > 0 ? node.CoverageAreaSqFt : criteria.CoveragePerSprinklerSqFt;
            double densityAchieved = (node.NodeType == NodeType.Sprinkler && isActive && cov > 0) ? q / cov : 0;

            if (node.NodeType == NodeType.Sprinkler && isActive)
            {
                sprinklerFlowTotal += q;
                activeSprinklerCount++;
            }

            double minReq = node.NodeType == NodeType.Sprinkler && isActive
                ? Math.Max(node.MinResidualPressurePsi, criteria.MinSprinklerPressurePsi)
                : (isActive ? node.MinResidualPressurePsi : 0);

            nodeResults.Add(new NodeResult
            {
                NodeId = node.Id,
                Label = node.Label,
                NodeType = node.NodeType,
                RevitElementId = node.RevitElementId,
                ZoneName = node.ZoneName,
                ElevationFt = node.ElevationFt,
                PressurePsi = p,
                MinRequiredPressurePsi = minReq,
                FlowGpm = q,
                KFactor = node.KFactor,
                CoverageAreaSqFt = cov,
                DensityAchievedGpmPerSqFt = densityAchieved,
                IsMostRemoteNode = string.Equals(node.Id, mostRemoteNodeId, StringComparison.OrdinalIgnoreCase),
                IsInRemoteDemandArea = isActive
            });
        }

        // Remote Area Summary
        double effectiveArea = criteria.DesignAreaSqFt;
        if (criteria.ApplyDrySystemAreaIncrease) effectiveArea *= 1.30;
        if (criteria.ApplyQuickResponseReduction) effectiveArea *= 0.60;
        int reqSprinklers = Math.Max(1, (int)Math.Ceiling(effectiveArea / Math.Max(1, criteria.CoveragePerSprinklerSqFt)));
        var remoteNodeObj = network.GetNode(mostRemoteNodeId);
        double sourcePressureBase = solve.NodePressuresPsi.GetValueOrDefault(sourceId, 0);

        double minFlowPerHead = HazenWilliams.MinimumSprinklerFlowGpm(
            criteria.DesignDensityGpmPerSqFt, criteria.CoveragePerSprinklerSqFt,
            criteria.DefaultSprinklerKFactor, criteria.MinSprinklerPressurePsi);

        // If no modeled sprinkler nodes exist, estimate theoretical NFPA 13 demand from density * area
        if (activeSprinklerCount == 0 && criteria.PrimaryCode is NfpaCode.Nfpa13_Sprinkler or NfpaCode.Combined_Nfpa13_14_24)
        {
            sprinklerFlowTotal = effectiveArea * criteria.DesignDensityGpmPerSqFt;
            diagnostics.Add(new DiagnosticMessage
            {
                Severity = WarningSeverity.Info,
                Code = "SPR-EST",
                Message = $"No sprinkler nodes active; sprinkler flow estimated from density × area = {sprinklerFlowTotal:0.0} gpm."
            });
        }

        var remoteAreaResult = new RemoteAreaResult
        {
            MostRemoteNodeId = mostRemoteNodeId,
            MostRemoteNodeLabel = remoteNodeObj?.Label ?? mostRemoteNodeId,
            MostRemoteNodeType = remoteNodeObj?.NodeType ?? NodeType.Junction,
            RemoteZoneName = remoteNodeObj?.ZoneName ?? "Default",
            RequiredSprinklerCount = reqSprinklers,
            ActiveSprinklerCount = activeSprinklerCount,
            EffectiveDesignAreaSqFt = effectiveArea,
            MinFlowPerSprinklerGpm = minFlowPerHead,
            ActualSprinklerDemandGpm = sprinklerFlowTotal,
            RequiredPressureAtRemoteNodePsi = solve.NodePressuresPsi.GetValueOrDefault(mostRemoteNodeId, 0),
            RequiredPressureAtSourcePsi = sourcePressureBase,
            TotalFrictionLossOnCriticalPathPsi = critFriction,
            TotalElevationHeadOnCriticalPathPsi = critElev,
            TotalEquivalentLengthOnCriticalPathFt = critEqLen,
            ActiveDemandNodeIds = activeNodeIds.ToList(),
            CriticalPathNodeIds = critNodes,
            CriticalPathPipeIds = critPipes
        };

        // --- FHC / Standpipe Calculation (NFPA 14) ---
        var fhcResult = CalculateFhcStandpipe(criteria, nodeResults, sourcePressureBase, diagnostics);

        // --- Fire Hydrant / Outside Hose Calculation (NFPA 13 / 24) ---
        var hydrantResult = CalculateHydrantDemand(criteria, sourcePressureBase);

        // --- Combine Totals & Check Governing Scenario ---
        double insideHoseGpm = fhcResult.Included
            ? (criteria.InsideHoseAllowanceOverrideGpm > 0
                ? criteria.InsideHoseAllowanceOverrideGpm
                : fhcResult.TotalStandpipeFlowGpm)
            : 0;

        double outsideHoseGpm = hydrantResult.Included
            ? (criteria.OutsideHoseAllowanceOverrideGpm > 0
                ? criteria.OutsideHoseAllowanceOverrideGpm
                : hydrantResult.TotalHydrantDemandGpm)
            : 0;

        // Check actual flow already carried by active FHC/hydrant nodes inside the hydraulic graph to avoid double counting
        double modeledFhcFlow = nodeResults
            .Where(n => n.IsInRemoteDemandArea && n.NodeType is NodeType.FhcCabinet or NodeType.LandingValve)
            .Sum(n => n.FlowGpm);
        double modeledHydrantFlow = nodeResults
            .Where(n => n.IsInRemoteDemandArea && n.NodeType == NodeType.FireHydrant)
            .Sum(n => n.FlowGpm);

        double addInsideHose = Math.Max(0, insideHoseGpm - modeledFhcFlow);
        double addOutsideHose = Math.Max(0, outsideHoseGpm - modeledHydrantFlow);

        double totalNetworkFlow = solve.NodeOutflowsGpm.Values.Sum();
        double totalDemandFlow;
        string governingScenario;

        switch (criteria.PrimaryCode)
        {
            case NfpaCode.Nfpa13_Sprinkler:
                var hazardPreset = NfpaCodeDatabase.GetHazardPreset(criteria.HazardClass);
                double nfpaHose = criteria.OutsideHoseAllowanceOverrideGpm > 0
                    ? criteria.OutsideHoseAllowanceOverrideGpm
                    : hazardPreset.TotalCombinedHoseGpm;
                outsideHoseGpm = nfpaHose;
                insideHoseGpm = criteria.InsideHoseAllowanceOverrideGpm;
                totalDemandFlow = Math.Max(totalNetworkFlow, sprinklerFlowTotal) + Math.Max(0, nfpaHose - modeledHydrantFlow - modeledFhcFlow);
                governingScenario = $"NFPA 13 Sprinkler ({hazardPreset.DisplayName}) + Hose Stream Allowance";
                break;

            case NfpaCode.Nfpa14_Standpipe:
                totalDemandFlow = Math.Max(totalNetworkFlow, fhcResult.TotalStandpipeFlowGpm);
                governingScenario = $"NFPA 14 Standpipe / FHC ({NfpaCodeDatabase.GetStandpipePreset(criteria.StandpipeClass).DisplayName})";
                break;

            case NfpaCode.Nfpa24_PrivateServiceMain:
                totalDemandFlow = Math.Max(totalNetworkFlow, hydrantResult.TotalHydrantDemandGpm);
                governingScenario = "NFPA 24 Private Fire Service Main / Fire Hydrants";
                break;

            default: // Combined NFPA 13 + 14 + 24
                totalDemandFlow = totalNetworkFlow + addInsideHose + addOutsideHose;
                governingScenario = "Combined Demand: Sprinklers (NFPA 13) + FHC/Standpipe (NFPA 14) + Hydrants (NFPA 24)";
                break;
        }

        double baseReqP = Math.Max(sourcePressureBase, Math.Max(fhcResult.RequiredSourcePressurePsi, hydrantResult.RequiredSourcePressurePsi));
        double safetyMargin = Math.Max(criteria.SafetyMarginPsi, baseReqP * (criteria.SafetyMarginPercent / 100.0));
        double finalReqP = baseReqP + safetyMargin;

        // Compare against City Water Supply test curve (N^1.85)
        double availCityP = network.WaterSupply.HasCitySupplyTest
            ? network.WaterSupply.GetAvailablePressurePsi(totalDemandFlow)
            : 0;
        double surplus = availCityP - finalReqP;
        bool adequate = network.WaterSupply.HasCitySupplyTest && surplus >= 0;

        if (!adequate)
        {
            diagnostics.Add(new DiagnosticMessage
            {
                Severity = WarningSeverity.Warning,
                Code = "PUMP-REQ",
                Message = network.WaterSupply.HasCitySupplyTest
                    ? $"City supply ({availCityP:0.0} psi @ {totalDemandFlow:0.0} gpm) is {Math.Abs(surplus):0.0} psi short of demand ({finalReqP:0.0} psi). Fire pump required per NFPA 20."
                    : "No city supply flow test provided. Fire pump sized for 100% of total demand pressure."
            });
        }

        if (!solve.Converged)
        {
            diagnostics.Add(new DiagnosticMessage
            {
                Severity = WarningSeverity.Warning,
                Code = "SOLVER-TOL",
                Message = $"Solver reached iteration limit with residual balance error {solve.MaxErrorPsi:0.00} psi. Verify network connectivity."
            });
        }

        if (criteria.SystemType == SprinklerSystemType.DryPipe && !criteria.ApplyDrySystemAreaIncrease)
        {
            diagnostics.Add(new DiagnosticMessage
            {
                Severity = WarningSeverity.Info,
                Code = "NFPA13-DRY",
                Message = "Dry pipe system selected: remember NFPA 13 §19.2.3.2.5 requires a 30% increase in design area unless exempted."
            });
        }

        // Fire Pump & Water Storage Tank Sizing (NFPA 20 & NFPA 22)
        double pumpHeadPsi = adequate ? 0 : (network.WaterSupply.HasCitySupplyTest ? Math.Max(0, finalReqP - availCityP) : finalReqP);
        // Practical design: when a dedicated fire tank feeds the pump, head = full finalReqP
        double sizingHeadPsi = network.WaterSupply.HasCitySupplyTest && pumpHeadPsi > 0 ? pumpHeadPsi : finalReqP;
        var pumpSizing = SizeFirePumpAndTank(totalDemandFlow, sizingHeadPsi, criteria);

        return new HydraulicCalculationResult
        {
            CalculatedAtUtc = DateTime.UtcNow,
            ProjectName = criteria.ProjectName,
            NetworkName = network.Name,
            SolverMethodUsed = solve.MethodUsed,
            Iterations = solve.Iterations,
            Converged = solve.Converged,
            MaxBalanceErrorPsi = solve.MaxErrorPsi,
            Criteria = criteria,
            WaterSupply = network.WaterSupply,
            RemoteArea = remoteAreaResult,
            FhcResult = fhcResult,
            HydrantResult = hydrantResult,
            PumpSizing = pumpSizing,
            SprinklerFlowGpm = sprinklerFlowTotal,
            InsideHoseFlowGpm = insideHoseGpm,
            OutsideHoseFlowGpm = outsideHoseGpm,
            TotalSystemDemandFlowGpm = totalDemandFlow,
            BaseRequiredSourcePressurePsi = baseReqP,
            SafetyMarginAppliedPsi = safetyMargin,
            FinalRequiredSourcePressurePsi = finalReqP,
            CityAvailablePressureAtDemandPsi = availCityP,
            PressureSurplusOrDeficitPsi = surplus,
            CitySupplyAdequate = adequate,
            GoverningScenario = governingScenario,
            NodeResults = nodeResults,
            PipeResults = pipeResults,
            Diagnostics = diagnostics
        };
    }

    private static FhcStandpipeResult CalculateFhcStandpipe(
        DesignCriteria criteria,
        List<NodeResult> nodeResults,
        double sourcePressurePsi,
        List<DiagnosticMessage> diagnostics)
    {
        bool included = criteria.IncludeFhcStandpipe && criteria.StandpipeClass != StandpipeClass.None;
        if (!included)
            return new FhcStandpipeResult { Included = false, StandpipeClass = StandpipeClass.None };

        var preset = NfpaCodeDatabase.GetStandpipePreset(criteria.StandpipeClass);
        int risers = Math.Max(1, criteria.NumberOfStandpipes);
        double primary = preset.FirstRiserFlowGpm;
        double additional = (risers - 1) * preset.AdditionalRiserFlowGpm;
        double cap = criteria.IsBuildingFullySprinklered
            ? preset.MaxTotalSprinkleredGpm
            : preset.MaxTotalUnsprinkleredGpm;
        double total = Math.Min(primary + additional, cap);

        double minRes = criteria.FhcMinResidualPressurePsi > 0
            ? criteria.FhcMinResidualPressurePsi
            : preset.MinResidualPressurePsi;

        // Elevation check for PRV warning (NFPA 14 max 175 psi static/flowing at hose connection)
        double maxElev = nodeResults.Count > 0 ? nodeResults.Max(n => n.ElevationFt) : 0;
        double minElev = nodeResults.Count > 0 ? nodeResults.Min(n => n.ElevationFt) : 0;
        double staticAtLowest = sourcePressurePsi - HazenWilliams.ElevationPressurePsi(minElev);
        bool prvRequired = staticAtLowest > preset.MaxStaticPressurePsi;

        if (prvRequired)
        {
            diagnostics.Add(new DiagnosticMessage
            {
                Severity = WarningSeverity.Warning,
                Code = "NFPA14-PRV",
                Message = $"Estimated lowest-level static pressure ({staticAtLowest:0.0} psi) exceeds NFPA 14 maximum {preset.MaxStaticPressurePsi:0} psi — Pressure-Reducing Valves (PRV) required."
            });
        }

        double elevReq = HazenWilliams.ElevationPressurePsi(Math.Max(0, maxElev - minElev));
        double estSourceP = nodeResults.Any(n => n.NodeType is NodeType.FhcCabinet or NodeType.LandingValve && n.IsInRemoteDemandArea)
            ? sourcePressurePsi
            : minRes + elevReq + 15.0; // allowance for riser friction if no FHC pipe modeled

        return new FhcStandpipeResult
        {
            Included = true,
            StandpipeClass = criteria.StandpipeClass,
            NumberOfStandpipes = risers,
            PrimaryRiserFlowGpm = primary,
            AdditionalRisersFlowGpm = Math.Max(0, total - primary),
            TotalStandpipeFlowGpm = total,
            MinResidualPressurePsi = minRes,
            RequiredSourcePressurePsi = estSourceP,
            StaticPressureMaxCheckPsi = staticAtLowest,
            PrvRequired = prvRequired,
            CodeReference = preset.CodeReference
        };
    }

    private static HydrantDemandResult CalculateHydrantDemand(DesignCriteria criteria, double sourcePressurePsi)
    {
        if (!criteria.IncludeFireHydrant)
            return new HydrantDemandResult { Included = false };

        var hazard = NfpaCodeDatabase.GetHazardPreset(criteria.HazardClass);
        int hydrants = Math.Max(1, criteria.NumberOfFlowingHydrants);
        double perHydrant = Math.Max(0, criteria.FlowPerHydrantGpm);
        double calcTotal = hydrants * perHydrant;
        double total = Math.Max(calcTotal, hazard.TotalCombinedHoseGpm);
        double minRes = Math.Max(20.0, criteria.HydrantMinResidualPressurePsi);

        return new HydrantDemandResult
        {
            Included = true,
            FlowingHydrantCount = hydrants,
            FlowPerHydrantGpm = perHydrant,
            NfpaOutsideHoseAllowanceGpm = hazard.TotalCombinedHoseGpm,
            TotalHydrantDemandGpm = total,
            MinResidualPressurePsi = minRes,
            RequiredSourcePressurePsi = Math.Max(minRes, sourcePressurePsi > 0 ? 0 : minRes + 10.0),
            CodeReference = "NFPA 13 Table 19.2.3.1.2 / NFPA 24"
        };
    }

    private static FirePumpSizingResult SizeFirePumpAndTank(
        double requiredFlowGpm,
        double requiredHeadPsi,
        DesignCriteria criteria)
    {
        double ratedStd = NfpaCodeDatabase.GetNextStandardNfpa20PumpFlowGpm(requiredFlowGpm);
        double eff = Math.Clamp(criteria.PumpEfficiency, 0.30, 0.95);
        double whp = requiredFlowGpm * requiredHeadPsi / 1714.3;
        double bhp = whp / eff;
        double kw = UnitConverter.HpToKw(bhp);

        double tankGal = requiredFlowGpm * criteria.DurationMinutes;
        double tankM3 = tankGal * UnitConverter.LpmPerGpm / 1000.0;

        return new FirePumpSizingResult
        {
            RatedFlowGpm = requiredFlowGpm,
            StandardNfpa20RatingGpm = ratedStd,
            RatedHeadPsi = requiredHeadPsi,
            RatedHeadFt = requiredHeadPsi * UnitConverter.FtHeadPerPsi,
            MaxChurnHeadPsi = requiredHeadPsi * 1.40,
            OverloadFlow150Gpm = ratedStd * 1.50,
            MinOverloadHead65Psi = requiredHeadPsi * 0.65,
            JockeyPumpFlowGpm = Math.Max(5.0, Math.Round(ratedStd * 0.01, 0)),
            JockeyPumpHeadPsi = requiredHeadPsi + 10.0,
            WaterHorsepowerHp = whp,
            BrakeHorsepowerHp = bhp,
            MotorPowerKw = kw,
            EfficiencyUsed = eff,
            TankVolumeUsGallons = tankGal,
            TankVolumeCubicMeters = tankM3,
            DurationMinutes = criteria.DurationMinutes,
            DriverType = criteria.PumpDriverType
        };
    }
}
