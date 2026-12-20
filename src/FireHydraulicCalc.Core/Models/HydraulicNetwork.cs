namespace FireHydraulicCalc.Core.Models;

/// <summary>
/// City water supply / hydrant flow test data (NFPA 13 / NFPA 291).
/// </summary>
public class WaterSupplyData
{
    public bool HasCitySupplyTest { get; set; } = true;
    public double StaticPressurePsi { get; set; } = 65.0;
    public double ResidualPressurePsi { get; set; } = 48.0;
    public double TestFlowGpm { get; set; } = 1000.0;

    /// <summary>Source elevation relative to datum in feet.</summary>
    public double SupplyElevationFt { get; set; }

    /// <summary>Calculates available pressure on the N^1.85 curve at any given flow rate (gpm).</summary>
    public double GetAvailablePressurePsi(double flowGpm)
    {
        if (flowGpm <= 0) return StaticPressurePsi;
        if (TestFlowGpm <= 0 || StaticPressurePsi <= ResidualPressurePsi)
            return StaticPressurePsi;

        double dropAtTest = StaticPressurePsi - ResidualPressurePsi;
        double dropAtFlow = dropAtTest * Math.Pow(flowGpm / TestFlowGpm, 1.85);
        return Math.Max(0, StaticPressurePsi - dropAtFlow);
    }

    /// <summary>Calculates maximum available flow at a given residual pressure (gpm).</summary>
    public double GetAvailableFlowAtPressureGpm(double residualPsi)
    {
        if (residualPsi >= StaticPressurePsi) return 0;
        if (TestFlowGpm <= 0 || StaticPressurePsi <= ResidualPressurePsi) return 0;
        double ratio = (StaticPressurePsi - residualPsi) / (StaticPressurePsi - ResidualPressurePsi);
        return TestFlowGpm * Math.Pow(ratio, 1.0 / 1.85);
    }
}

/// <summary>
/// User-configurable design parameters matching NFPA 13, NFPA 14, NFPA 24, and NFPA 20.
/// </summary>
public class DesignCriteria
{
    public string ProjectName { get; set; } = "Fire Protection Hydraulic Calculation";
    public string EngineerName { get; set; } = string.Empty;
    public string BuildingArea { get; set; } = "Main Building";

    public UnitSystem DisplayUnits { get; set; } = UnitSystem.IP;
    public NfpaCode PrimaryCode { get; set; } = NfpaCode.Combined_Nfpa13_14_24;
    public HazardClass HazardClass { get; set; } = HazardClass.OrdinaryHazardGroup1;
    public SprinklerSystemType SystemType { get; set; } = SprinklerSystemType.WetPipe;
    public PipeMaterialType DefaultPipeMaterial { get; set; } = PipeMaterialType.BlackSteelSch40_Wet;

    /// <summary>Override C-factor if desired; null uses pipe material default.</summary>
    public double? CFactorOverride { get; set; }

    /// <summary>NFPA 13 design density (gpm/ft²).</summary>
    public double DesignDensityGpmPerSqFt { get; set; } = 0.15;

    /// <summary>NFPA 13 remote design area (ft²).</summary>
    public double DesignAreaSqFt { get; set; } = 1500.0;

    /// <summary>Maximum protection area per sprinkler head (ft²).</summary>
    public double CoveragePerSprinklerSqFt { get; set; } = 130.0;

    /// <summary>Default sprinkler K-factor (gpm/√psi).</summary>
    public double DefaultSprinklerKFactor { get; set; } = 5.6;

    /// <summary>Minimum sprinkler operating pressure (psi) — NFPA 13 §28.2.4.7.1 is 7 psi.</summary>
    public double MinSprinklerPressurePsi { get; set; } = 7.0;

    /// <summary>Include quick-response area reduction per NFPA 13 §19.2.3.2.3 (optional).</summary>
    public bool ApplyQuickResponseReduction { get; set; }

    /// <summary>Dry pipe / double-interlock preaction 30% area increase per NFPA 13.</summary>
    public bool ApplyDrySystemAreaIncrease { get; set; }

    // --- FHC / Standpipe (NFPA 14) ---
    public bool IncludeFhcStandpipe { get; set; } = true;
    public StandpipeClass StandpipeClass { get; set; } = StandpipeClass.ClassIII_Combined;
    public int NumberOfStandpipes { get; set; } = 1;
    public bool IsBuildingFullySprinklered { get; set; } = true;
    public double InsideHoseAllowanceOverrideGpm { get; set; } // 0 = auto from NFPA code
    public double FhcMinResidualPressurePsi { get; set; } = 100.0;

    // --- Fire Hydrant / Outside Hose (NFPA 13 / NFPA 24) ---
    public bool IncludeFireHydrant { get; set; } = true;
    public int NumberOfFlowingHydrants { get; set; } = 1;
    public double FlowPerHydrantGpm { get; set; } = 250.0;
    public double HydrantMinResidualPressurePsi { get; set; } = 20.0;
    public double OutsideHoseAllowanceOverrideGpm { get; set; } // 0 = auto from NFPA code

    // --- Duration, Safety Cushion & Pump Sizing (NFPA 20 / 22) ---
    public int DurationMinutes { get; set; } = 60;
    public double SafetyMarginPsi { get; set; } = 5.0; // Common AHJ/Elite Fire safety buffer (psi or 10%)
    public double SafetyMarginPercent { get; set; } = 0.0;
    public double PumpEfficiency { get; set; } = 0.75;
    public PumpDriverType PumpDriverType { get; set; } = PumpDriverType.ElectricMotor;
    public bool IncludeVelocityPressure { get; set; } = true;
    public NetworkTopologyMode SolverMode { get; set; } = NetworkTopologyMode.AutoDetect;
}

/// <summary>
/// Full hydraulic network graph ready for calculation or export.
/// </summary>
public class HydraulicNetwork
{
    public string Name { get; set; } = "Fire Network";
    public string SourceNodeId { get; set; } = string.Empty;
    public DesignCriteria Criteria { get; set; } = new();
    public WaterSupplyData WaterSupply { get; set; } = new();
    public List<HydraulicNode> Nodes { get; set; } = new();
    public List<HydraulicPipe> Pipes { get; set; } = new();

    public HydraulicNode? GetNode(string id) =>
        Nodes.FirstOrDefault(n => string.Equals(n.Id, id, StringComparison.OrdinalIgnoreCase));

    public HydraulicPipe? GetPipe(string id) =>
        Pipes.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
}
