using FireHydraulicCalc.Core.Models;

namespace FireHydraulicCalc.Core.Standards;

/// <summary>
/// Equivalent straight pipe lengths (ft of Schedule 40 steel, C=120) per
/// NFPA 13 Table 28.2.3.1.1 (2022/2025) / Table 27.2.3.1.1 (2019),
/// including C-factor and internal diameter adjustment factors.
/// </summary>
public static class NfpaFittingTable
{
    private static readonly double[] Sizes =
        [0.5, 0.75, 1.0, 1.25, 1.5, 2.0, 2.5, 3.0, 3.5, 4.0, 5.0, 6.0, 8.0, 10.0, 12.0];

    // Values in feet of Sch 40 steel pipe at C = 120
    private static readonly Dictionary<FittingType, double[]> TableFt = new()
    {
        [FittingType.Elbow45] =
            [1, 1, 1, 1, 2, 2, 3, 3, 3, 4, 5, 7, 9, 11, 13],

        [FittingType.Elbow90Standard] =
            [1, 2, 2, 3, 4, 5, 6, 7, 8, 10, 12, 14, 18, 22, 27],

        [FittingType.Elbow90LongTurn] =
            [0.5, 1, 2, 2, 2, 3, 4, 5, 5, 6, 8, 9, 13, 16, 18],

        [FittingType.TeeOrCrossFlowTurn] =
            [3, 4, 5, 6, 8, 10, 12, 15, 17, 20, 25, 30, 35, 50, 60],

        [FittingType.TeeFlowRun] =
            [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0],

        [FittingType.ButterflyValve] =
            [0, 0, 0, 0, 0, 6, 7, 10, 0, 12, 9, 10, 12, 19, 21],

        [FittingType.GateValve] =
            [0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 3, 4, 5, 6],

        [FittingType.SwingCheckValve] =
            [0, 0, 5, 7, 9, 11, 14, 16, 19, 22, 27, 32, 45, 55, 65],

        [FittingType.AlarmCheckValve] =
            [0, 0, 0, 0, 0, 0, 0, 0, 0, 20, 0, 27, 29, 0, 0],

        [FittingType.DelugeOrDryValve] =
            [0, 0, 0, 0, 0, 0, 0, 0, 0, 38, 0, 38, 38, 0, 0],

        [FittingType.GlobeValve] =
            [16, 22, 28, 36, 45, 56, 67, 83, 99, 115, 140, 170, 225, 280, 340],

        [FittingType.ReducerOrExpansion] =
            [0.5, 0.5, 1, 1, 1, 1.5, 2, 2.5, 2.5, 3, 3.5, 4, 5, 6, 7]
    };

    /// <summary>
    /// NFPA 13 Table 28.2.3.1.3.1 C-factor adjustment multiplier: (C / 120)^1.85.
    /// </summary>
    public static double GetCFactorMultiplier(double cFactor) =>
        Math.Pow(cFactor / 120.0, 1.85);

    /// <summary>
    /// NFPA 13 §28.2.3.1.2 internal diameter adjustment multiplier: (d_actual / d_sch40)^4.87.
    /// </summary>
    public static double GetDiameterMultiplier(double actualIdIn, double nominalIn)
    {
        double sch40Id = PipeMaterialLibrary.GetSch40InternalDiameterIn(nominalIn);
        if (sch40Id <= 0 || actualIdIn <= 0) return 1.0;
        return Math.Pow(actualIdIn / sch40Id, 4.87);
    }

    /// <summary>
    /// Returns the unadjusted equivalent length (ft) for Schedule 40 steel at C=120.
    /// </summary>
    public static double GetBaseEquivalentLengthFt(FittingType fitting, double nominalDiameterIn)
    {
        if (!TableFt.TryGetValue(fitting, out double[]? values))
            return 0.0;

        int index = 0;
        double minDiff = double.MaxValue;
        for (int i = 0; i < Sizes.Length; i++)
        {
            double diff = Math.Abs(Sizes[i] - nominalDiameterIn);
            if (diff < minDiff)
            {
                minDiff = diff;
                index = i;
            }
        }
        return values[index];
    }

    /// <summary>
    /// Returns the adjusted equivalent length (ft) accounting for pipe C-factor and actual internal diameter.
    /// </summary>
    public static double GetAdjustedEquivalentLengthFt(
        FittingType fitting,
        double nominalDiameterIn,
        double actualInternalDiameterIn,
        double cFactor)
    {
        double baseEq = GetBaseEquivalentLengthFt(fitting, nominalDiameterIn);
        if (baseEq <= 0) return 0.0;
        return baseEq * GetCFactorMultiplier(cFactor) * GetDiameterMultiplier(actualInternalDiameterIn, nominalDiameterIn);
    }

    public static string GetShortLabel(FittingType fitting) => fitting switch
    {
        FittingType.Elbow45 => "45° Elb",
        FittingType.Elbow90Standard => "90° Elb",
        FittingType.Elbow90LongTurn => "90° LT",
        FittingType.TeeOrCrossFlowTurn => "Tee-T",
        FittingType.TeeFlowRun => "Tee-Run",
        FittingType.ButterflyValve => "BFV",
        FittingType.GateValve => "Gate",
        FittingType.SwingCheckValve => "Chk",
        FittingType.AlarmCheckValve => "AlarmV",
        FittingType.DelugeOrDryValve => "Dry/DelV",
        FittingType.GlobeValve => "Globe",
        FittingType.ReducerOrExpansion => "Red",
        _ => fitting.ToString()
    };

    public static (double totalEqFt, string summary) ComputeFittingsTotal(
        IEnumerable<FittingEntry> fittings,
        double nominalDiameterIn,
        double actualInternalDiameterIn,
        double cFactor)
    {
        double total = 0;
        var parts = new List<string>();
        foreach (var entry in fittings)
        {
            if (entry.Quantity <= 0) continue;
            double single = GetAdjustedEquivalentLengthFt(entry.Type, nominalDiameterIn, actualInternalDiameterIn, cFactor);
            total += single * entry.Quantity;
            parts.Add($"{entry.Quantity}x {GetShortLabel(entry.Type)}");
        }
        return (total, string.Join(", ", parts));
    }
}
