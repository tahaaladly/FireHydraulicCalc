using FireHydraulicCalc.Core.Models;

namespace FireHydraulicCalc.Core.Reporting;

/// <summary>
/// Built-in realistic NFPA sample fire protection networks so engineers can test,
/// validate, and compare calculations immediately before connecting a Revit model.
/// </summary>
public static class SampleNetworks
{
    /// <summary>
    /// Office Building — Light Hazard Tree Sprinkler System (NFPA 13) with 2 branch lines,
    /// cross main, riser, alarm check valve, plus FHC Class III standpipe allowance.
    /// </summary>
    public static HydraulicNetwork CreateOfficeLightHazardTree()
    {
        var net = new HydraulicNetwork
        {
            Name = "Office Floor — Light Hazard Tree (Sample)",
            SourceNodeId = "SRC",
            Criteria = new DesignCriteria
            {
                ProjectName = "Sample Office Tower — Level 4 Fire Protection",
                HazardClass = HazardClass.LightHazard,
                PrimaryCode = NfpaCode.Combined_Nfpa13_14_24,
                DefaultPipeMaterial = PipeMaterialType.BlackSteelSch40_Wet,
                DesignDensityGpmPerSqFt = 0.10,
                DesignAreaSqFt = 1500,
                CoveragePerSprinklerSqFt = 200,
                DefaultSprinklerKFactor = 5.6,
                MinSprinklerPressurePsi = 7.0,
                IncludeFhcStandpipe = true,
                StandpipeClass = StandpipeClass.ClassIII_Combined,
                NumberOfStandpipes = 1,
                IncludeFireHydrant = true,
                NumberOfFlowingHydrants = 1,
                FlowPerHydrantGpm = 250,
                DurationMinutes = 30,
                SafetyMarginPsi = 5.0
            },
            WaterSupply = new WaterSupplyData
            {
                HasCitySupplyTest = true,
                StaticPressurePsi = 75,
                ResidualPressurePsi = 58,
                TestFlowGpm = 1000
            }
        };

        net.Nodes.AddRange([
            new HydraulicNode { Id = "SRC", Label = "Pump / City Header", NodeType = NodeType.Source, ElevationFt = 0, XFt = 0, YFt = 0, ZoneName = "Pump Room" },
            new HydraulicNode { Id = "R1", Label = "Riser Base Alarm Valve", NodeType = NodeType.Junction, ElevationFt = 4, XFt = 0, YFt = 10, ZoneName = "Riser" },
            new HydraulicNode { Id = "R4", Label = "Level 4 Floor Tee", NodeType = NodeType.RiserTop, ElevationFt = 48, XFt = 0, YFt = 10, ZoneName = "Level 4" },
            new HydraulicNode { Id = "CM1", Label = "Cross Main J1", NodeType = NodeType.Junction, ElevationFt = 48, XFt = 60, YFt = 10, ZoneName = "Level 4" },
            new HydraulicNode { Id = "CM2", Label = "Cross Main J2 (Remote)", NodeType = NodeType.Junction, ElevationFt = 48, XFt = 120, YFt = 10, ZoneName = "Level 4" },
            new HydraulicNode { Id = "FHC1", Label = "Stair A FHC Class III", NodeType = NodeType.FhcCabinet, ElevationFt = 46, XFt = 15, YFt = 10, FixedFlowGpm = 250, MinResidualPressurePsi = 100, ZoneName = "Level 4" },

            // Branch Line 1 (nearer)
            new HydraulicNode { Id = "S1", Label = "Sprinkler B1-1", NodeType = NodeType.Sprinkler, ElevationFt = 49, XFt = 60, YFt = 25, KFactor = 5.6, CoverageAreaSqFt = 200, MinResidualPressurePsi = 7, ZoneName = "Level 4 North" },
            new HydraulicNode { Id = "S2", Label = "Sprinkler B1-2", NodeType = NodeType.Sprinkler, ElevationFt = 49, XFt = 60, YFt = 40, KFactor = 5.6, CoverageAreaSqFt = 200, MinResidualPressurePsi = 7, ZoneName = "Level 4 North" },
            new HydraulicNode { Id = "S3", Label = "Sprinkler B1-3", NodeType = NodeType.Sprinkler, ElevationFt = 49, XFt = 60, YFt = 55, KFactor = 5.6, CoverageAreaSqFt = 200, MinResidualPressurePsi = 7, ZoneName = "Level 4 North" },

            // Branch Line 2 (most remote)
            new HydraulicNode { Id = "S4", Label = "Sprinkler B2-1", NodeType = NodeType.Sprinkler, ElevationFt = 49, XFt = 120, YFt = 25, KFactor = 5.6, CoverageAreaSqFt = 200, MinResidualPressurePsi = 7, ZoneName = "Level 4 Remote" },
            new HydraulicNode { Id = "S5", Label = "Sprinkler B2-2", NodeType = NodeType.Sprinkler, ElevationFt = 49, XFt = 120, YFt = 40, KFactor = 5.6, CoverageAreaSqFt = 200, MinResidualPressurePsi = 7, ZoneName = "Level 4 Remote" },
            new HydraulicNode { Id = "S6", Label = "Sprinkler B2-3 (End)", NodeType = NodeType.Sprinkler, ElevationFt = 49, XFt = 120, YFt = 55, KFactor = 5.6, CoverageAreaSqFt = 200, MinResidualPressurePsi = 7, ZoneName = "Level 4 Remote" },
            new HydraulicNode { Id = "S7", Label = "Sprinkler B2-4 (Far End)", NodeType = NodeType.Sprinkler, ElevationFt = 49, XFt = 120, YFt = 70, KFactor = 5.6, CoverageAreaSqFt = 200, MinResidualPressurePsi = 7, ZoneName = "Level 4 Remote" },
            new HydraulicNode { Id = "HYD1", Label = "Yard Hydrant H1", NodeType = NodeType.FireHydrant, ElevationFt = 0, XFt = -80, YFt = -20, FixedFlowGpm = 250, MinResidualPressurePsi = 20, ZoneName = "Exterior Yard" }
        ]);

        net.Pipes.AddRange([
            new HydraulicPipe { Id = "P-SRC", Label = "Underground Lead-In", StartNodeId = "SRC", EndNodeId = "R1", NominalDiameterIn = 6, LengthFt = 40, Fittings = [new() { Type = FittingType.GateValve }, new() { Type = FittingType.SwingCheckValve }] },
            new HydraulicPipe { Id = "P-HYD", Label = "Hydrant Lateral", StartNodeId = "SRC", EndNodeId = "HYD1", NominalDiameterIn = 6, LengthFt = 90, MaterialOverride = PipeMaterialType.DuctileIron_CementLined, Fittings = [new() { Type = FittingType.Elbow90Standard }, new() { Type = FittingType.GateValve }] },
            new HydraulicPipe { Id = "P-RSR", Label = "Fire Riser 4\"", StartNodeId = "R1", EndNodeId = "R4", NominalDiameterIn = 4, LengthFt = 44, Fittings = [new() { Type = FittingType.AlarmCheckValve }, new() { Type = FittingType.ButterflyValve }, new() { Type = FittingType.TeeOrCrossFlowTurn }] },
            new HydraulicPipe { Id = "P-FHC", Label = "FHC Branch", StartNodeId = "R4", EndNodeId = "FHC1", NominalDiameterIn = 2.5, LengthFt = 18, Fittings = [new() { Type = FittingType.Elbow90Standard, Quantity = 2 }, new() { Type = FittingType.GateValve }] },
            new HydraulicPipe { Id = "P-CM1", Label = "Cross Main 3\"", StartNodeId = "R4", EndNodeId = "CM1", NominalDiameterIn = 3, LengthFt = 60, Fittings = [new() { Type = FittingType.TeeFlowRun }] },
            new HydraulicPipe { Id = "P-CM2", Label = "Cross Main 2.5\"", StartNodeId = "CM1", EndNodeId = "CM2", NominalDiameterIn = 2.5, LengthFt = 60, Fittings = [new() { Type = FittingType.TeeOrCrossFlowTurn }] },

            // Branch 1
            new HydraulicPipe { Id = "P-B1A", Label = "BL1-Seg1", StartNodeId = "CM1", EndNodeId = "S1", NominalDiameterIn = 1.5, LengthFt = 15, Fittings = [new() { Type = FittingType.TeeOrCrossFlowTurn }] },
            new HydraulicPipe { Id = "P-B1B", Label = "BL1-Seg2", StartNodeId = "S1", EndNodeId = "S2", NominalDiameterIn = 1.25, LengthFt = 15 },
            new HydraulicPipe { Id = "P-B1C", Label = "BL1-Seg3", StartNodeId = "S2", EndNodeId = "S3", NominalDiameterIn = 1.0, LengthFt = 15 },

            // Branch 2 (most remote)
            new HydraulicPipe { Id = "P-B2A", Label = "BL2-Seg1", StartNodeId = "CM2", EndNodeId = "S4", NominalDiameterIn = 1.5, LengthFt = 15, Fittings = [new() { Type = FittingType.Elbow90Standard }] },
            new HydraulicPipe { Id = "P-B2B", Label = "BL2-Seg2", StartNodeId = "S4", EndNodeId = "S5", NominalDiameterIn = 1.25, LengthFt = 15 },
            new HydraulicPipe { Id = "P-B2C", Label = "BL2-Seg3", StartNodeId = "S5", EndNodeId = "S6", NominalDiameterIn = 1.25, LengthFt = 15 },
            new HydraulicPipe { Id = "P-B2D", Label = "BL2-Seg4", StartNodeId = "S6", EndNodeId = "S7", NominalDiameterIn = 1.0, LengthFt = 15 }
        ]);

        return net;
    }

    /// <summary>
    /// Warehouse — Ordinary Hazard Group 2 Looped/Gridded Sprinkler Network solved via Hardy Cross.
    /// </summary>
    public static HydraulicNetwork CreateWarehouseLoopedGrid()
    {
        var net = new HydraulicNetwork
        {
            Name = "Warehouse — OH2 Looped Grid (Hardy Cross)",
            SourceNodeId = "SRC",
            Criteria = new DesignCriteria
            {
                ProjectName = "Logistics Warehouse — Gridded OH2 Sprinkler System",
                HazardClass = HazardClass.OrdinaryHazardGroup2,
                PrimaryCode = NfpaCode.Nfpa13_Sprinkler,
                DefaultPipeMaterial = PipeMaterialType.BlackSteelSch10_Wet,
                DesignDensityGpmPerSqFt = 0.20,
                DesignAreaSqFt = 1500,
                CoveragePerSprinklerSqFt = 120,
                DefaultSprinklerKFactor = 8.0,
                MinSprinklerPressurePsi = 7.0,
                IncludeFhcStandpipe = false,
                IncludeFireHydrant = true,
                NumberOfFlowingHydrants = 1,
                FlowPerHydrantGpm = 250,
                DurationMinutes = 60,
                SolverMode = NetworkTopologyMode.HardyCrossLoop
            },
            WaterSupply = new WaterSupplyData
            {
                HasCitySupplyTest = true,
                StaticPressurePsi = 62,
                ResidualPressurePsi = 45,
                TestFlowGpm = 1200
            }
        };

        net.Nodes.AddRange([
            new HydraulicNode { Id = "SRC", Label = "Riser Base", NodeType = NodeType.Source, ElevationFt = 0, XFt = 0, YFt = 0 },
            new HydraulicNode { Id = "M1", Label = "Main West 1", NodeType = NodeType.Junction, ElevationFt = 28, XFt = 0, YFt = 40 },
            new HydraulicNode { Id = "M2", Label = "Main West 2", NodeType = NodeType.Junction, ElevationFt = 28, XFt = 0, YFt = 80 },
            new HydraulicNode { Id = "E1", Label = "Main East 1", NodeType = NodeType.Junction, ElevationFt = 28, XFt = 80, YFt = 40 },
            new HydraulicNode { Id = "E2", Label = "Main East 2", NodeType = NodeType.Junction, ElevationFt = 28, XFt = 80, YFt = 80 },
            new HydraulicNode { Id = "S1", Label = "Grid Head 1", NodeType = NodeType.Sprinkler, ElevationFt = 29, XFt = 20, YFt = 40, KFactor = 8.0, CoverageAreaSqFt = 120, IsActiveInDemand = true },
            new HydraulicNode { Id = "S2", Label = "Grid Head 2", NodeType = NodeType.Sprinkler, ElevationFt = 29, XFt = 40, YFt = 40, KFactor = 8.0, CoverageAreaSqFt = 120, IsActiveInDemand = true },
            new HydraulicNode { Id = "S3", Label = "Grid Head 3", NodeType = NodeType.Sprinkler, ElevationFt = 29, XFt = 60, YFt = 40, KFactor = 8.0, CoverageAreaSqFt = 120, IsActiveInDemand = true },
            new HydraulicNode { Id = "S4", Label = "Grid Head 4", NodeType = NodeType.Sprinkler, ElevationFt = 29, XFt = 20, YFt = 80, KFactor = 8.0, CoverageAreaSqFt = 120, IsActiveInDemand = true },
            new HydraulicNode { Id = "S5", Label = "Grid Head 5", NodeType = NodeType.Sprinkler, ElevationFt = 29, XFt = 40, YFt = 80, KFactor = 8.0, CoverageAreaSqFt = 120, IsActiveInDemand = true },
            new HydraulicNode { Id = "S6", Label = "Grid Head 6", NodeType = NodeType.Sprinkler, ElevationFt = 29, XFt = 60, YFt = 80, KFactor = 8.0, CoverageAreaSqFt = 120, IsActiveInDemand = true }
        ]);

        net.Pipes.AddRange([
            new HydraulicPipe { Id = "RSR", StartNodeId = "SRC", EndNodeId = "M1", NominalDiameterIn = 4, LengthFt = 28, Fittings = [new() { Type = FittingType.AlarmCheckValve }] },
            new HydraulicPipe { Id = "MW", StartNodeId = "M1", EndNodeId = "M2", NominalDiameterIn = 4, LengthFt = 40 },
            new HydraulicPipe { Id = "ME", StartNodeId = "E1", EndNodeId = "E2", NominalDiameterIn = 4, LengthFt = 40 },
            new HydraulicPipe { Id = "B1-1", StartNodeId = "M1", EndNodeId = "S1", NominalDiameterIn = 2, LengthFt = 20 },
            new HydraulicPipe { Id = "B1-2", StartNodeId = "S1", EndNodeId = "S2", NominalDiameterIn = 2, LengthFt = 20 },
            new HydraulicPipe { Id = "B1-3", StartNodeId = "S2", EndNodeId = "S3", NominalDiameterIn = 2, LengthFt = 20 },
            new HydraulicPipe { Id = "B1-4", StartNodeId = "S3", EndNodeId = "E1", NominalDiameterIn = 2, LengthFt = 20 },
            new HydraulicPipe { Id = "B2-1", StartNodeId = "M2", EndNodeId = "S4", NominalDiameterIn = 2, LengthFt = 20 },
            new HydraulicPipe { Id = "B2-2", StartNodeId = "S4", EndNodeId = "S5", NominalDiameterIn = 2, LengthFt = 20 },
            new HydraulicPipe { Id = "B2-3", StartNodeId = "S5", EndNodeId = "S6", NominalDiameterIn = 2, LengthFt = 20 },
            new HydraulicPipe { Id = "B2-4", StartNodeId = "S6", EndNodeId = "E2", NominalDiameterIn = 2, LengthFt = 20 }
        ]);

        return net;
    }
}
