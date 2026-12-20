using FireHydraulicCalc.Core.Models;

namespace FireHydraulicCalc.Core.Standards;

public sealed record PipeMaterialSpec(
    PipeMaterialType MaterialType,
    string DisplayName,
    double DefaultCFactor,
    string StandardReference,
    Dictionary<double, double> InternalDiametersIn);

/// <summary>
/// Authoritative pipe material library with Hazen-Williams C-factors (NFPA 13 Table 28.2.4.8.1)
/// and actual internal diameters (inches) for standard nominal fire protection pipe sizes.
/// </summary>
public static class PipeMaterialLibrary
{
    // Nominal pipe sizes (inches)
    public static readonly double[] StandardNominalSizesIn =
        [0.75, 1.0, 1.25, 1.5, 2.0, 2.5, 3.0, 3.5, 4.0, 5.0, 6.0, 8.0, 10.0, 12.0];

    // Actual IDs — ASME B36.10 Schedule 40 Steel
    private static readonly Dictionary<double, double> Sch40SteelIds = new()
    {
        [0.75] = 0.824, [1.0] = 1.049, [1.25] = 1.380, [1.5] = 1.610,
        [2.0] = 2.067, [2.5] = 2.469, [3.0] = 3.068, [3.5] = 3.548,
        [4.0] = 4.026, [5.0] = 5.047, [6.0] = 6.065, [8.0] = 7.981,
        [10.0] = 10.020, [12.0] = 12.000
    };

    // Actual IDs — ASME B36.10 Schedule 10 Steel (common lightwall fire mains/lines)
    private static readonly Dictionary<double, double> Sch10SteelIds = new()
    {
        [0.75] = 0.884, [1.0] = 1.097, [1.25] = 1.442, [1.5] = 1.682,
        [2.0] = 2.157, [2.5] = 2.635, [3.0] = 3.260, [3.5] = 3.760,
        [4.0] = 4.260, [5.0] = 5.295, [6.0] = 6.357, [8.0] = 8.249,
        [10.0] = 10.420, [12.0] = 12.390
    };

    // Actual IDs — BlazeMaster CPVC SDR 13.5 (ASTM F442)
    private static readonly Dictionary<double, double> CpvcIds = new()
    {
        [0.75] = 0.874, [1.0] = 1.101, [1.25] = 1.394, [1.5] = 1.598,
        [2.0] = 2.003, [2.5] = 2.423, [3.0] = 2.951, [3.5] = 3.400,
        [4.0] = 3.834, [5.0] = 4.728, [6.0] = 5.644, [8.0] = 7.348,
        [10.0] = 9.156, [12.0] = 10.860
    };

    // Actual IDs — Copper Tube Type L (ASTM B88)
    private static readonly Dictionary<double, double> CopperTypeLIds = new()
    {
        [0.75] = 0.785, [1.0] = 1.025, [1.25] = 1.265, [1.5] = 1.505,
        [2.0] = 1.985, [2.5] = 2.465, [3.0] = 2.945, [3.5] = 3.425,
        [4.0] = 3.905, [5.0] = 4.875, [6.0] = 5.845, [8.0] = 7.725,
        [10.0] = 9.625, [12.0] = 11.565
    };

    // Actual IDs — Copper Tube Type M (ASTM B88)
    private static readonly Dictionary<double, double> CopperTypeMIds = new()
    {
        [0.75] = 0.811, [1.0] = 1.055, [1.25] = 1.291, [1.5] = 1.527,
        [2.0] = 2.009, [2.5] = 2.495, [3.0] = 2.981, [3.5] = 3.459,
        [4.0] = 3.935, [5.0] = 4.907, [6.0] = 5.881, [8.0] = 7.785,
        [10.0] = 9.701, [12.0] = 11.617
    };

    // Actual IDs — Ductile Iron Class 52 Cement-Lined (AWWA C151 / NFPA 24)
    private static readonly Dictionary<double, double> DuctileIronCementIds = new()
    {
        [3.0] = 3.34, [4.0] = 4.16, [6.0] = 6.16, [8.0] = 8.27,
        [10.0] = 10.28, [12.0] = 12.34, [14.0] = 14.34, [16.0] = 16.36
    };

    // Actual IDs — Ductile Iron Unlined
    private static readonly Dictionary<double, double> DuctileIronUnlinedIds = new()
    {
        [3.0] = 3.46, [4.0] = 4.28, [6.0] = 6.28, [8.0] = 8.39,
        [10.0] = 10.40, [12.0] = 12.46
    };

    // Actual IDs — HDPE DR 11 (AWWA C906 Underground Fire Main)
    private static readonly Dictionary<double, double> HdpeDr11Ids = new()
    {
        [2.0] = 1.917, [3.0] = 2.826, [4.0] = 3.633, [6.0] = 5.349,
        [8.0] = 6.963, [10.0] = 8.678, [12.0] = 10.293
    };

    private static readonly Dictionary<PipeMaterialType, PipeMaterialSpec> Specs = new()
    {
        [PipeMaterialType.BlackSteelSch40_Wet] = new(
            PipeMaterialType.BlackSteelSch40_Wet,
            "Black Steel — Schedule 40 (Wet System, C=120)",
            120, "ASTM A53 / A135 / A795 — NFPA 13", Sch40SteelIds),

        [PipeMaterialType.BlackSteelSch10_Wet] = new(
            PipeMaterialType.BlackSteelSch10_Wet,
            "Black Steel — Schedule 10 (Wet System, C=120)",
            120, "ASTM A135 / A795 — NFPA 13", Sch10SteelIds),

        [PipeMaterialType.BlackSteelSch40_Dry] = new(
            PipeMaterialType.BlackSteelSch40_Dry,
            "Black Steel — Schedule 40 (Dry/Preaction, C=100)",
            100, "ASTM A53 / A795 — NFPA 13", Sch40SteelIds),

        [PipeMaterialType.GalvanizedSteel_Wet] = new(
            PipeMaterialType.GalvanizedSteel_Wet,
            "Galvanized Steel — Schedule 40 (Wet System, C=120)",
            120, "ASTM A53 Galv. — NFPA 13", Sch40SteelIds),

        [PipeMaterialType.GalvanizedSteel_Dry] = new(
            PipeMaterialType.GalvanizedSteel_Dry,
            "Galvanized Steel — Schedule 40 (Dry System, C=100)",
            100, "ASTM A53 Galv. — NFPA 13", Sch40SteelIds),

        [PipeMaterialType.Cpvc_Blazemaster] = new(
            PipeMaterialType.Cpvc_Blazemaster,
            "CPVC Fire Sprinkler Pipe SDR 13.5 (C=150)",
            150, "ASTM F442 / UL Listed — NFPA 13", CpvcIds),

        [PipeMaterialType.CopperTypeL] = new(
            PipeMaterialType.CopperTypeL,
            "Copper Tube — Type L (C=150)",
            150, "ASTM B88 — NFPA 13", CopperTypeLIds),

        [PipeMaterialType.CopperTypeM] = new(
            PipeMaterialType.CopperTypeM,
            "Copper Tube — Type M (C=150)",
            150, "ASTM B88 — NFPA 13", CopperTypeMIds),

        [PipeMaterialType.DuctileIron_CementLined] = new(
            PipeMaterialType.DuctileIron_CementLined,
            "Ductile Iron — Cement-Lined (C=140)",
            140, "AWWA C151 / NFPA 24", DuctileIronCementIds),

        [PipeMaterialType.DuctileIron_Unlined] = new(
            PipeMaterialType.DuctileIron_Unlined,
            "Ductile Iron — Unlined (C=100)",
            100, "AWWA C151 / NFPA 24", DuctileIronUnlinedIds),

        [PipeMaterialType.Hdpe_Underground] = new(
            PipeMaterialType.Hdpe_Underground,
            "HDPE DR-11 Underground Main (C=150)",
            150, "AWWA C906 / FM / NFPA 24", HdpeDr11Ids)
    };

    public static IReadOnlyList<PipeMaterialSpec> AllMaterials => Specs.Values.ToList();

    public static PipeMaterialSpec GetSpec(PipeMaterialType material) => Specs[material];

    public static double GetCFactor(PipeMaterialType material) => Specs[material].DefaultCFactor;

    public static double GetSch40InternalDiameterIn(double nominalDiameterIn) =>
        LookupNearest(Sch40SteelIds, nominalDiameterIn);

    public static double GetInternalDiameterIn(PipeMaterialType material, double nominalDiameterIn) =>
        LookupNearest(Specs[material].InternalDiametersIn, nominalDiameterIn);

    /// <summary>
    /// Suggests the nearest standard nominal size (in) matching a Revit pipe diameter (in).
    /// </summary>
    public static double SnapToNearestNominalSize(double diameterIn)
    {
        double best = StandardNominalSizesIn[0];
        double bestDiff = Math.Abs(diameterIn - best);
        foreach (double size in StandardNominalSizesIn)
        {
            double diff = Math.Abs(diameterIn - size);
            if (diff < bestDiff)
            {
                bestDiff = diff;
                best = size;
            }
        }
        return best;
    }

    private static double LookupNearest(Dictionary<double, double> map, double nominalIn)
    {
        if (map.TryGetValue(nominalIn, out double exact))
            return exact;

        // If outside table range (e.g., 1" on ductile iron), fall back to nearest available or nominal
        double closestKey = map.Keys.OrderBy(k => Math.Abs(k - nominalIn)).First();
        if (Math.Abs(closestKey - nominalIn) <= 0.5)
            return map[closestKey];

        // Reasonable fallback for non-standard/very large sizes
        return Sch40SteelIds.TryGetValue(nominalIn, out double sch40) ? sch40 : nominalIn;
    }
}
