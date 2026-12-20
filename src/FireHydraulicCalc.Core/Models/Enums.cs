namespace FireHydraulicCalc.Core.Models;

/// <summary>
/// Unit system used for display and data entry (internal solver uses IP: gpm, psi, ft, in).
/// </summary>
public enum UnitSystem
{
    IP, // US Customary: gpm, psi, ft, in, ft²
    SI  // Metric: L/min, bar, m, mm, m²
}

/// <summary>
/// Primary NFPA reference code driving hydraulic rules and allowances.
/// </summary>
public enum NfpaCode
{
    Nfpa13_Sprinkler,
    Nfpa14_Standpipe,
    Nfpa24_PrivateServiceMain,
    Combined_Nfpa13_14_24
}

/// <summary>
/// NFPA 13 occupancy hazard classification.
/// </summary>
public enum HazardClass
{
    LightHazard,
    OrdinaryHazardGroup1,
    OrdinaryHazardGroup2,
    ExtraHazardGroup1,
    ExtraHazardGroup2,
    Custom
}

/// <summary>
/// NFPA 13 sprinkler system type (affects default steel C-factor).
/// </summary>
public enum SprinklerSystemType
{
    WetPipe,
    DryPipe,
    Preaction,
    Deluge
}

/// <summary>
/// NFPA 14 standpipe / Fire Hose Cabinet (FHC) classification.
/// </summary>
public enum StandpipeClass
{
    None,
    ClassI_2_5in,    // 500 gpm @ 100 psi (1st riser) + 250 gpm each add'l riser
    ClassII_1_5in,   // 100 gpm @ 65 psi
    ClassIII_Combined // 500 gpm @ 100 psi (2.5") + optional 100 gpm (1.5")
}

/// <summary>
/// Supported fire protection pipe materials with NFPA 13 C-factors and actual internal diameters.
/// </summary>
public enum PipeMaterialType
{
    BlackSteelSch40_Wet,     // C = 120
    BlackSteelSch10_Wet,     // C = 120
    BlackSteelSch40_Dry,     // C = 100
    GalvanizedSteel_Wet,     // C = 120
    GalvanizedSteel_Dry,     // C = 100
    Cpvc_Blazemaster,        // C = 150
    CopperTypeL,             // C = 150
    CopperTypeM,             // C = 150
    DuctileIron_CementLined, // C = 140
    DuctileIron_Unlined,     // C = 100
    Hdpe_Underground         // C = 140 (or 150 per manufacturer)
}

/// <summary>
/// Hydraulic node role in the fire fighting piping network.
/// </summary>
public enum NodeType
{
    Junction,
    Source,         // City main / fire pump discharge / riser base
    Sprinkler,      // Automatic sprinkler head
    FhcCabinet,     // Fire Hose Cabinet (1.5" or 2.5" hose valve)
    LandingValve,   // Standpipe 2.5" landing valve
    FireHydrant,    // Exterior or yard fire hydrant
    BreechingInlet, // Fire Department Connection (FDC)
    RiserTop
}

/// <summary>
/// Standard pipe fittings per NFPA 13 Table 28.2.3.1.1 (2022/2025) / Table 27.2.3.1.1 (2019).
/// </summary>
public enum FittingType
{
    Elbow45,
    Elbow90Standard,
    Elbow90LongTurn,
    TeeOrCrossFlowTurn, // Branch flow (90° turn)
    TeeFlowRun,         // Straight-through (no loss per NFPA 13 when constant diameter)
    ButterflyValve,
    GateValve,
    SwingCheckValve,
    AlarmCheckValve,
    DelugeOrDryValve,
    GlobeValve,
    ReducerOrExpansion
}

/// <summary>
/// Severity level for engineering diagnostics and NFPA compliance checks.
/// </summary>
public enum WarningSeverity
{
    Info,
    Warning,
    Critical
}

/// <summary>
/// Solver mode for the hydraulic network engine.
/// </summary>
public enum NetworkTopologyMode
{
    AutoDetect,
    TreeBalancing, // Classic NFPA 13 / Elite Fire node pressure balancing
    HardyCrossLoop // Loop/grid flow redistribution + node balancing
}

/// <summary>
/// Fire pump driver type for sizing recommendations per NFPA 20.
/// </summary>
public enum PumpDriverType
{
    ElectricMotor,
    DieselEngine
}
