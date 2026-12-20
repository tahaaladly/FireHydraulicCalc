using FireHydraulicCalc.Core.Engine;
using FireHydraulicCalc.Core.Models;
using FireHydraulicCalc.Core.Reporting;
using FireHydraulicCalc.Core.Standards;
using FireHydraulicCalc.Core.Utilities;
using Xunit;

namespace FireHydraulicCalc.Core.Tests;

public class HydraulicEngineTests
{
    [Fact]
    public void HazenWilliams_IpAndSi_MatchHandCalculation()
    {
        // 100 gpm in 2" Sch 40 black steel (ID = 2.067 in, C = 120)
        double pfIp = HazenWilliams.FrictionLossPerFtIp(100.0, 120.0, 2.067);
        Assert.InRange(pfIp, 0.093, 0.095); // textbook ~0.094 psi/ft

        double qLpm = UnitConverter.GpmToLpm(100.0);
        double dMm = UnitConverter.InchesToMm(2.067);
        double pfSiBarPerM = HazenWilliams.FrictionLossPerMeterSi(qLpm, 120.0, dMm);
        double pfIpConverted = UnitConverter.PsiToBar(pfIp) / UnitConverter.MeterPerFt;
        Assert.InRange(Math.Abs(pfSiBarPerM - pfIpConverted), 0, 0.0002);
    }

    [Fact]
    public void VelocityAndVelocityPressure_MatchNfpa13()
    {
        double velFps = HazenWilliams.VelocityFps(200.0, 3.068); // 3" Sch 40
        Assert.InRange(velFps, 8.6, 8.75);

        double velMps = HazenWilliams.VelocityMps(UnitConverter.GpmToLpm(200.0), UnitConverter.InchesToMm(3.068));
        Assert.InRange(Math.Abs(velMps - UnitConverter.FpsToMps(velFps)), 0, 0.02);

        double vpPsi = HazenWilliams.VelocityPressurePsi(200.0, 3.068);
        Assert.InRange(vpPsi, 0.50, 0.52);
    }

    [Fact]
    public void NfpaFittingTable_AppliesCFactorAndBoreMultipliers()
    {
        // C = 100 -> 0.713, C = 120 -> 1.00, C = 150 -> 1.511
        Assert.InRange(NfpaFittingTable.GetCFactorMultiplier(100), 0.70, 0.72);
        Assert.InRange(NfpaFittingTable.GetCFactorMultiplier(120), 0.999, 1.001);
        Assert.InRange(NfpaFittingTable.GetCFactorMultiplier(150), 1.50, 1.52);

        // 2" standard 90° elbow on Sch 40 (C=120) = 5 ft
        double eqSch40 = NfpaFittingTable.GetAdjustedEquivalentLengthFt(FittingType.Elbow90Standard, 2.0, 2.067, 120);
        Assert.Equal(5.0, eqSch40, 2);

        // Sch 10 (larger ID = 2.157 in) increases equivalent length via (2.157/2.067)^4.87
        double eqSch10 = NfpaFittingTable.GetAdjustedEquivalentLengthFt(FittingType.Elbow90Standard, 2.0, 2.157, 120);
        Assert.True(eqSch10 > eqSch40);
    }

    [Fact]
    public void PipeMaterialLibrary_ResolvesActualDiametersAndCFactors()
    {
        Assert.Equal(120, PipeMaterialLibrary.GetCFactor(PipeMaterialType.BlackSteelSch40_Wet));
        Assert.Equal(100, PipeMaterialLibrary.GetCFactor(PipeMaterialType.BlackSteelSch40_Dry));
        Assert.Equal(150, PipeMaterialLibrary.GetCFactor(PipeMaterialType.Cpvc_Blazemaster));
        Assert.Equal(140, PipeMaterialLibrary.GetCFactor(PipeMaterialType.DuctileIron_CementLined));

        Assert.Equal(4.026, PipeMaterialLibrary.GetInternalDiameterIn(PipeMaterialType.BlackSteelSch40_Wet, 4.0), 3);
        Assert.Equal(4.260, PipeMaterialLibrary.GetInternalDiameterIn(PipeMaterialType.BlackSteelSch10_Wet, 4.0), 3);
        Assert.Equal(4.0, PipeMaterialLibrary.SnapToNearestNominalSize(4.05));
    }

    [Fact]
    public void OfficeLightHazardTree_FindsMostRemoteDemandAndSizesPump()
    {
        var net = SampleNetworks.CreateOfficeLightHazardTree();
        var result = new DemandCalculator().Calculate(net);

        Assert.True(result.TotalSystemDemandFlowGpm > 0);
        Assert.True(result.FinalRequiredSourcePressurePsi > 100); // Level 4 elevation + FHC 100 psi + friction
        Assert.True(result.RemoteArea.CriticalPathPipeIds.Count >= 3);
        Assert.Contains(result.PipeResults, p => p.IsOnCriticalPath);
        Assert.Contains(result.NodeResults, n => n.IsMostRemoteNode);
        Assert.True(result.PumpSizing.StandardNfpa20RatingGpm >= result.TotalSystemDemandFlowGpm);
        Assert.True(result.PumpSizing.TankVolumeUsGallons > 0);
    }

    [Fact]
    public void WarehouseLoopedGrid_HardyCrossConvergesAndConservesMass()
    {
        var net = SampleNetworks.CreateWarehouseLoopedGrid();
        var result = new DemandCalculator().Calculate(net);

        Assert.Contains("Hardy Cross", result.SolverMethodUsed);
        Assert.True(result.Converged, $"Hardy Cross did not converge; residual={result.MaxBalanceErrorPsi}");
        Assert.True(result.MaxBalanceErrorPsi < 0.05);

        // Check mass balance (KCL) at junction E1 (connected to ME, B1-4)
        double riserFlow = Math.Abs(result.PipeResults.First(p => p.PipeId == "RSR").FlowGpm);
        double totalSprinklerOut = result.NodeResults.Where(n => n.NodeType == NodeType.Sprinkler).Sum(n => n.FlowGpm);
        Assert.InRange(Math.Abs(riserFlow - totalSprinklerOut), 0, 0.5);

        // Every active sprinkler must meet its required minimum pressure
        foreach (var s in result.NodeResults.Where(n => n.IsInRemoteDemandArea))
            Assert.True(s.MeetsPressureRequirement, $"Node {s.NodeId} P={s.PressurePsi:0.00} < Min={s.MinRequiredPressurePsi:0.00}");
    }

    [Fact]
    public void WaterSupplyCurve_MatchesN185Law()
    {
        var supply = new WaterSupplyData
        {
            StaticPressurePsi = 70,
            ResidualPressurePsi = 50,
            TestFlowGpm = 1000
        };

        Assert.Equal(70, supply.GetAvailablePressurePsi(0), 3);
        Assert.Equal(50, supply.GetAvailablePressurePsi(1000), 2);
        // At 500 gpm, friction drop = 20 * (0.5)^1.85 ≈ 5.548 psi -> P ≈ 64.45 psi
        Assert.InRange(supply.GetAvailablePressurePsi(500), 64.3, 64.6);
    }

    [Fact]
    public void ReportExporters_GenerateValidHtmlWithSvgAndCsv()
    {
        var net = SampleNetworks.CreateOfficeLightHazardTree();
        var result = new DemandCalculator().Calculate(net);

        string htmlIp = EliteReportExporter.GenerateHtmlReport(result, UnitSystem.IP);
        Assert.Contains("<svg", htmlIp);
        Assert.Contains("NFPA 13", htmlIp);
        Assert.Contains("CRIT", htmlIp);

        string htmlSi = EliteReportExporter.GenerateHtmlReport(result, UnitSystem.SI);
        Assert.Contains("L/min", htmlSi);
        Assert.Contains("bar", htmlSi);

        string csv = EliteReportExporter.GenerateCsvExport(result);
        Assert.Contains("PIPE,", csv);
        Assert.Contains("NODE,", csv);
    }

    [Fact]
    public void TreeBalancing_IdenticalParallelBranchesBalanceEqually()
    {
        // Symmetric Y-junction with two sprinklers at different pipe lengths must balance upstream pressure identically
        var net = new HydraulicNetwork
        {
            Name = "Asymmetric Balance Check",
            SourceNodeId = "SRC",
            Criteria = new DesignCriteria
            {
                PrimaryCode = NfpaCode.Nfpa13_Sprinkler,
                IncludeFhcStandpipe = false,
                IncludeFireHydrant = false,
                DefaultPipeMaterial = PipeMaterialType.BlackSteelSch40_Wet,
                DesignDensityGpmPerSqFt = 0.15,
                DesignAreaSqFt = 260,
                CoveragePerSprinklerSqFt = 130,
                DefaultSprinklerKFactor = 5.6,
                MinSprinklerPressurePsi = 7.0
            }
        };

        net.Nodes.AddRange([
            new HydraulicNode { Id = "SRC", NodeType = NodeType.Source, ElevationFt = 0 },
            new HydraulicNode { Id = "J1", NodeType = NodeType.Junction, ElevationFt = 10 },
            new HydraulicNode { Id = "S_SHORT", NodeType = NodeType.Sprinkler, ElevationFt = 10, KFactor = 5.6, CoverageAreaSqFt = 130, IsActiveInDemand = true },
            new HydraulicNode { Id = "S_LONG", NodeType = NodeType.Sprinkler, ElevationFt = 10, KFactor = 5.6, CoverageAreaSqFt = 130, IsActiveInDemand = true }
        ]);

        net.Pipes.AddRange([
            new HydraulicPipe { Id = "MAIN", StartNodeId = "SRC", EndNodeId = "J1", NominalDiameterIn = 2.5, LengthFt = 20 },
            new HydraulicPipe { Id = "B_SHORT", StartNodeId = "J1", EndNodeId = "S_SHORT", NominalDiameterIn = 1.0, LengthFt = 10 },
            new HydraulicPipe { Id = "B_LONG", StartNodeId = "J1", EndNodeId = "S_LONG", NominalDiameterIn = 1.0, LengthFt = 60 }
        ]);

        var result = new DemandCalculator().Calculate(net);
        double qShort = result.NodeResults.First(n => n.NodeId == "S_SHORT").FlowGpm;
        double qLong = result.NodeResults.First(n => n.NodeId == "S_LONG").FlowGpm;

        // Shorter/lower-loss branch MUST flow MORE water than the longer remote branch to equalize pressure at J1!
        Assert.True(qShort > qLong, $"Expected short branch flow ({qShort:0.00}) > long branch flow ({qLong:0.00})");
        Assert.Equal("S_LONG", result.RemoteArea.MostRemoteNodeId);
        Assert.InRange(result.MaxBalanceErrorPsi, 0, 0.05);
    }
}
