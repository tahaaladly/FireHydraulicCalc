using FireHydraulicCalc.Core.Models;

namespace FireHydraulicCalc.Core.Standards;

/// <summary>
/// NFPA 13 hazard design curve point &amp; hose allowance specification.
/// </summary>
public sealed record HazardCodePreset(
    HazardClass HazardClass,
    string DisplayName,
    double DefaultDensityGpmPerSqFt,
    double DefaultDesignAreaSqFt,
    double MaxCoveragePerSprinklerSqFt,
    double InsideHoseGpm,
    double TotalCombinedHoseGpm,
    int DurationMinutes,
    double MaxRiserAreaSqFt,
    string Examples,
    string CodeReference);

/// <summary>
/// NFPA 14 standpipe / FHC class specification.
/// </summary>
public sealed record StandpipeCodePreset(
    StandpipeClass StandpipeClass,
    string DisplayName,
    double FirstRiserFlowGpm,
    double AdditionalRiserFlowGpm,
    double MaxTotalSprinkleredGpm,
    double MaxTotalUnsprinkleredGpm,
    double MinResidualPressurePsi,
    double MaxFlowingPressurePsi,
    double MaxStaticPressurePsi,
    string CodeReference);

/// <summary>
/// Central database for NFPA 13, NFPA 14, NFPA 24, and NFPA 20 standard values.
/// </summary>
public static class NfpaCodeDatabase
{
    /// <summary>Standard NFPA 20 rated fire pump capacities (gpm).</summary>
    public static readonly double[] StandardNfpa20PumpFlowsGpm =
    [
        25, 50, 100, 150, 200, 250, 300, 400, 450, 500,
        750, 1000, 1250, 1500, 2000, 2500, 3000, 3500, 4000, 4500, 5000
    ];

    /// <summary>Common UL/FM listed sprinkler nominal K-factors (gpm/√psi).</summary>
    public static readonly double[] StandardSprinklerKFactors =
        [2.8, 4.2, 5.6, 8.0, 11.2, 14.0, 16.8, 22.4, 25.2, 28.0];

    private static readonly Dictionary<HazardClass, HazardCodePreset> Hazards = new()
    {
        [HazardClass.LightHazard] = new(
            HazardClass.LightHazard,
            "Light Hazard (LH)",
            DefaultDensityGpmPerSqFt: 0.10,
            DefaultDesignAreaSqFt: 1500,
            MaxCoveragePerSprinklerSqFt: 225,
            InsideHoseGpm: 0,
            TotalCombinedHoseGpm: 100,
            DurationMinutes: 30,
            MaxRiserAreaSqFt: 52000,
            Examples: "Offices, hospitals, schools, hotels, residential corridors",
            CodeReference: "NFPA 13 Fig. 19.2.3.1.1 & Table 19.2.3.1.2"),

        [HazardClass.OrdinaryHazardGroup1] = new(
            HazardClass.OrdinaryHazardGroup1,
            "Ordinary Hazard Group 1 (OH1)",
            DefaultDensityGpmPerSqFt: 0.15,
            DefaultDesignAreaSqFt: 1500,
            MaxCoveragePerSprinklerSqFt: 130,
            InsideHoseGpm: 0,
            TotalCombinedHoseGpm: 250,
            DurationMinutes: 60,
            MaxRiserAreaSqFt: 52000,
            Examples: "Parking garages, restaurants, bakeries, laundries, light manufacturing",
            CodeReference: "NFPA 13 Fig. 19.2.3.1.1 & Table 19.2.3.1.2"),

        [HazardClass.OrdinaryHazardGroup2] = new(
            HazardClass.OrdinaryHazardGroup2,
            "Ordinary Hazard Group 2 (OH2)",
            DefaultDensityGpmPerSqFt: 0.20,
            DefaultDesignAreaSqFt: 1500,
            MaxCoveragePerSprinklerSqFt: 130,
            InsideHoseGpm: 0,
            TotalCombinedHoseGpm: 250,
            DurationMinutes: 60,
            MaxRiserAreaSqFt: 52000,
            Examples: "Retail stores, libraries, machine shops, warehouses (low-piled)",
            CodeReference: "NFPA 13 Fig. 19.2.3.1.1 & Table 19.2.3.1.2"),

        [HazardClass.ExtraHazardGroup1] = new(
            HazardClass.ExtraHazardGroup1,
            "Extra Hazard Group 1 (EH1)",
            DefaultDensityGpmPerSqFt: 0.30,
            DefaultDesignAreaSqFt: 2500,
            MaxCoveragePerSprinklerSqFt: 100,
            InsideHoseGpm: 0,
            TotalCombinedHoseGpm: 500,
            DurationMinutes: 90,
            MaxRiserAreaSqFt: 40000,
            Examples: "Aircraft hangars, foundries, printing, hydraulic oil areas",
            CodeReference: "NFPA 13 Fig. 19.2.3.1.1 & Table 19.2.3.1.2"),

        [HazardClass.ExtraHazardGroup2] = new(
            HazardClass.ExtraHazardGroup2,
            "Extra Hazard Group 2 (EH2)",
            DefaultDensityGpmPerSqFt: 0.40,
            DefaultDesignAreaSqFt: 2500,
            MaxCoveragePerSprinklerSqFt: 100,
            InsideHoseGpm: 0,
            TotalCombinedHoseGpm: 500,
            DurationMinutes: 120,
            MaxRiserAreaSqFt: 40000,
            Examples: "Flammable liquid spraying, asphalt saturating, varnish dipping",
            CodeReference: "NFPA 13 Fig. 19.2.3.1.1 & Table 19.2.3.1.2"),

        [HazardClass.Custom] = new(
            HazardClass.Custom,
            "Custom / User-Defined",
            DefaultDensityGpmPerSqFt: 0.15,
            DefaultDesignAreaSqFt: 1500,
            MaxCoveragePerSprinklerSqFt: 130,
            InsideHoseGpm: 0,
            TotalCombinedHoseGpm: 250,
            DurationMinutes: 60,
            MaxRiserAreaSqFt: 52000,
            Examples: "Special hazard, storage, ESFR, or local AHJ criteria",
            CodeReference: "User-specified / AHJ approved")
    };

    private static readonly Dictionary<StandpipeClass, StandpipeCodePreset> Standpipes = new()
    {
        [StandpipeClass.None] = new(
            StandpipeClass.None, "None (Sprinkler Only)",
            0, 0, 0, 0, 0, 0, 0, "—"),

        [StandpipeClass.ClassI_2_5in] = new(
            StandpipeClass.ClassI_2_5in, "Class I — 2½\" (65 mm) Fire Dept.",
            FirstRiserFlowGpm: 500, AdditionalRiserFlowGpm: 250,
            MaxTotalSprinkleredGpm: 1000, MaxTotalUnsprinkleredGpm: 1250,
            MinResidualPressurePsi: 100, MaxFlowingPressurePsi: 175, MaxStaticPressurePsi: 175,
            CodeReference: "NFPA 14 §7.8 & §7.10"),

        [StandpipeClass.ClassII_1_5in] = new(
            StandpipeClass.ClassII_1_5in, "Class II — 1½\" (40 mm) Occupant Hose",
            FirstRiserFlowGpm: 100, AdditionalRiserFlowGpm: 0,
            MaxTotalSprinkleredGpm: 100, MaxTotalUnsprinkleredGpm: 100,
            MinResidualPressurePsi: 65, MaxFlowingPressurePsi: 100, MaxStaticPressurePsi: 175,
            CodeReference: "NFPA 14 §7.8 & §7.10"),

        [StandpipeClass.ClassIII_Combined] = new(
            StandpipeClass.ClassIII_Combined, "Class III — Combined 2½\" + 1½\" FHC",
            FirstRiserFlowGpm: 500, AdditionalRiserFlowGpm: 250,
            MaxTotalSprinkleredGpm: 1000, MaxTotalUnsprinkleredGpm: 1250,
            MinResidualPressurePsi: 100, MaxFlowingPressurePsi: 175, MaxStaticPressurePsi: 175,
            CodeReference: "NFPA 14 §7.8 & §7.10")
    };

    public static IReadOnlyList<HazardCodePreset> AllHazards => Hazards.Values.ToList();
    public static IReadOnlyList<StandpipeCodePreset> AllStandpipes => Standpipes.Values.ToList();

    public static HazardCodePreset GetHazardPreset(HazardClass hazard) => Hazards[hazard];
    public static StandpipeCodePreset GetStandpipePreset(StandpipeClass standpipe) => Standpipes[standpipe];

    /// <summary>
    /// Selects the next standard NFPA 20 rated pump capacity >= requiredFlowGpm.
    /// </summary>
    public static double GetNextStandardNfpa20PumpFlowGpm(double requiredFlowGpm)
    {
        foreach (double rating in StandardNfpa20PumpFlowsGpm)
        {
            if (rating >= requiredFlowGpm)
                return rating;
        }
        return Math.Ceiling(requiredFlowGpm / 500.0) * 500.0;
    }

    /// <summary>
    /// Applies NFPA 13 preset defaults to a DesignCriteria object when hazard changes.
    /// </summary>
    public static void ApplyHazardPreset(DesignCriteria criteria, HazardClass hazard)
    {
        var preset = GetHazardPreset(hazard);
        criteria.HazardClass = hazard;
        if (hazard != HazardClass.Custom)
        {
            criteria.DesignDensityGpmPerSqFt = preset.DefaultDensityGpmPerSqFt;
            criteria.DesignAreaSqFt = preset.DefaultDesignAreaSqFt;
            criteria.CoveragePerSprinklerSqFt = preset.MaxCoveragePerSprinklerSqFt;
            criteria.DurationMinutes = preset.DurationMinutes;
        }
    }
}
