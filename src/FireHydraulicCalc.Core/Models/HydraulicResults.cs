namespace FireHydraulicCalc.Core.Models;

/// <summary>
/// Engineering warning or code compliance notice produced during calculation.
/// </summary>
public class DiagnosticMessage
{
    public WarningSeverity Severity { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? RelatedElementId { get; set; }
}

/// <summary>
/// Hydraulic result for a single pipe segment (mirrors Elite Fire Pipe Calculation Summary).
/// </summary>
public class PipeResult
{
    public string PipeId { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string StartNodeId { get; set; } = string.Empty;
    public string EndNodeId { get; set; } = string.Empty;
    public long? RevitElementId { get; set; }
    public List<long> RevitFittingElementIds { get; set; } = new();

    public PipeMaterialType Material { get; set; }
    public string MaterialName { get; set; } = string.Empty;
    public double NominalDiameterIn { get; set; }
    public double ActualInternalDiameterIn { get; set; }
    public double CFactor { get; set; }

    /// <summary>Signed flow in gpm (positive = StartNode -> EndNode).</summary>
    public double FlowGpm { get; set; }

    /// <summary>Velocity in ft/s.</summary>
    public double VelocityFps { get; set; }

    /// <summary>Velocity pressure in psi.</summary>
    public double VelocityPressurePsi { get; set; }

    /// <summary>Physical straight length in ft.</summary>
    public double LengthFt { get; set; }

    /// <summary>Adjusted equivalent length of fittings in ft.</summary>
    public double FittingEquivalentLengthFt { get; set; }

    /// <summary>Total effective length (L + Le) in ft.</summary>
    public double TotalLengthFt { get; set; }

    /// <summary>Friction loss per foot (psi/ft).</summary>
    public double FrictionLossPerFt { get; set; }

    /// <summary>Total friction loss in pipe + fittings (psi).</summary>
    public double FrictionLossPsi { get; set; }

    /// <summary>Elevation pressure difference (End - Start) in psi.</summary>
    public double ElevationLossPsi { get; set; }

    /// <summary>Fixed device pressure loss (psi).</summary>
    public double FixedLossPsi { get; set; }

    /// <summary>Total head/pressure change along the segment (psi).</summary>
    public double TotalLossPsi { get; set; }

    /// <summary>Upstream pressure at start of flow direction (psi).</summary>
    public double UpstreamPressurePsi { get; set; }

    /// <summary>Downstream pressure at end of flow direction (psi).</summary>
    public double DownstreamPressurePsi { get; set; }

    /// <summary>True if this pipe lies on the most hydraulically demanding (critical) path.</summary>
    public bool IsOnCriticalPath { get; set; }

    /// <summary>Summary string of fittings used (e.g., "2x 90° Elb, 1x Tee-T").</summary>
    public string FittingsSummary { get; set; } = string.Empty;
}

/// <summary>
/// Hydraulic result for a single node (sprinkler, FHC, hydrant, junction, source).
/// </summary>
public class NodeResult
{
    public string NodeId { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public NodeType NodeType { get; set; }
    public long? RevitElementId { get; set; }
    public string ZoneName { get; set; } = string.Empty;

    public double ElevationFt { get; set; }
    public double PressurePsi { get; set; }
    public double MinRequiredPressurePsi { get; set; }
    public double FlowGpm { get; set; }
    public double KFactor { get; set; }
    public double CoverageAreaSqFt { get; set; }
    public double DensityAchievedGpmPerSqFt { get; set; }

    public bool IsMostRemoteNode { get; set; }
    public bool IsInRemoteDemandArea { get; set; }
    public bool MeetsPressureRequirement => PressurePsi + 0.01 >= MinRequiredPressurePsi;
}

/// <summary>
/// Details of the most remote demand area / critical path analysis.
/// </summary>
public class RemoteAreaResult
{
    public string MostRemoteNodeId { get; set; } = string.Empty;
    public string MostRemoteNodeLabel { get; set; } = string.Empty;
    public NodeType MostRemoteNodeType { get; set; }
    public string RemoteZoneName { get; set; } = string.Empty;

    public int RequiredSprinklerCount { get; set; }
    public int ActiveSprinklerCount { get; set; }
    public double EffectiveDesignAreaSqFt { get; set; }
    public double MinFlowPerSprinklerGpm { get; set; }
    public double ActualSprinklerDemandGpm { get; set; }
    public double RequiredPressureAtRemoteNodePsi { get; set; }
    public double RequiredPressureAtSourcePsi { get; set; }

    public double TotalFrictionLossOnCriticalPathPsi { get; set; }
    public double TotalElevationHeadOnCriticalPathPsi { get; set; }
    public double TotalEquivalentLengthOnCriticalPathFt { get; set; }

    public List<string> ActiveDemandNodeIds { get; set; } = new();
    public List<string> CriticalPathNodeIds { get; set; } = new();
    public List<string> CriticalPathPipeIds { get; set; } = new();
}

/// <summary>
/// Breakdown of FHC / Standpipe demand per NFPA 14.
/// </summary>
public class FhcStandpipeResult
{
    public bool Included { get; set; }
    public StandpipeClass StandpipeClass { get; set; }
    public int NumberOfStandpipes { get; set; }
    public double PrimaryRiserFlowGpm { get; set; }
    public double AdditionalRisersFlowGpm { get; set; }
    public double TotalStandpipeFlowGpm { get; set; }
    public double MinResidualPressurePsi { get; set; }
    public double RequiredSourcePressurePsi { get; set; }
    public double StaticPressureMaxCheckPsi { get; set; }
    public bool PrvRequired { get; set; }
    public string CodeReference { get; set; } = "NFPA 14 §7.8 / §7.10";
}

/// <summary>
/// Breakdown of Fire Hydrant &amp; Outside Hose demand per NFPA 13 / NFPA 24.
/// </summary>
public class HydrantDemandResult
{
    public bool Included { get; set; }
    public int FlowingHydrantCount { get; set; }
    public double FlowPerHydrantGpm { get; set; }
    public double NfpaOutsideHoseAllowanceGpm { get; set; }
    public double TotalHydrantDemandGpm { get; set; }
    public double MinResidualPressurePsi { get; set; }
    public double RequiredSourcePressurePsi { get; set; }
    public string CodeReference { get; set; } = "NFPA 13 Table 19.2.3.1.2 / NFPA 24";
}

/// <summary>
/// Fire pump &amp; water storage tank sizing summary per NFPA 20 &amp; NFPA 22.
/// </summary>
public class FirePumpSizingResult
{
    public double RatedFlowGpm { get; set; }
    public double StandardNfpa20RatingGpm { get; set; }
    public double RatedHeadPsi { get; set; }
    public double RatedHeadFt { get; set; }

    /// <summary>NFPA 20 max churn pressure (≤ 140% of rated head).</summary>
    public double MaxChurnHeadPsi { get; set; }

    /// <summary>NFPA 20 overload point (150% flow at ≥ 65% of rated head).</summary>
    public double OverloadFlow150Gpm { get; set; }
    public double MinOverloadHead65Psi { get; set; }

    /// <summary>Jockey pump sizing rule of thumb (1% flow or ~10-20 gpm, +10 psi above main pump).</summary>
    public double JockeyPumpFlowGpm { get; set; }
    public double JockeyPumpHeadPsi { get; set; }

    public double WaterHorsepowerHp { get; set; }
    public double BrakeHorsepowerHp { get; set; }
    public double MotorPowerKw { get; set; }
    public double EfficiencyUsed { get; set; }

    /// <summary>Required dedicated fire water tank volume.</summary>
    public double TankVolumeUsGallons { get; set; }
    public double TankVolumeCubicMeters { get; set; }
    public int DurationMinutes { get; set; }
    public PumpDriverType DriverType { get; set; }
}

/// <summary>
/// Complete hydraulic calculation result across network, remote area, FHC, hydrants, and pump sizing.
/// </summary>
public class HydraulicCalculationResult
{
    public DateTime CalculatedAtUtc { get; set; } = DateTime.UtcNow;
    public string ProjectName { get; set; } = string.Empty;
    public string NetworkName { get; set; } = string.Empty;
    public string SolverMethodUsed { get; set; } = string.Empty;
    public int Iterations { get; set; }
    public bool Converged { get; set; }
    public double MaxBalanceErrorPsi { get; set; }

    public DesignCriteria Criteria { get; set; } = new();
    public WaterSupplyData WaterSupply { get; set; } = new();

    public RemoteAreaResult RemoteArea { get; set; } = new();
    public FhcStandpipeResult FhcResult { get; set; } = new();
    public HydrantDemandResult HydrantResult { get; set; } = new();
    public FirePumpSizingResult PumpSizing { get; set; } = new();

    // --- System Demand Totals ---
    public double SprinklerFlowGpm { get; set; }
    public double InsideHoseFlowGpm { get; set; }
    public double OutsideHoseFlowGpm { get; set; }
    public double TotalSystemDemandFlowGpm { get; set; }
    public double BaseRequiredSourcePressurePsi { get; set; }
    public double SafetyMarginAppliedPsi { get; set; }
    public double FinalRequiredSourcePressurePsi { get; set; }

    // --- Supply Comparison ---
    public double CityAvailablePressureAtDemandPsi { get; set; }
    public double PressureSurplusOrDeficitPsi { get; set; }
    public bool CitySupplyAdequate { get; set; }
    public bool FirePumpRequired => !CitySupplyAdequate;

    /// <summary>Total building fire demand mode label (e.g., "Governing: Sprinkler + Hose").</summary>
    public string GoverningScenario { get; set; } = string.Empty;

    public List<NodeResult> NodeResults { get; set; } = new();
    public List<PipeResult> PipeResults { get; set; } = new();
    public List<DiagnosticMessage> Diagnostics { get; set; } = new();
}
