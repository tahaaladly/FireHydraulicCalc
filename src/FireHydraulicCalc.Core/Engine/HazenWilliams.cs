using FireHydraulicCalc.Core.Utilities;

namespace FireHydraulicCalc.Core.Engine;

/// <summary>
/// Core NFPA 13 Hazen-Williams hydraulic equations (both IP and SI formulas provided).
/// Internal solver uses IP units: gpm, psi, ft, in.
/// </summary>
public static class HazenWilliams
{
    public const double HazenWilliamsExponent = 1.85;
    public const double DiameterExponent = 4.87;

    /// <summary>
    /// Hazen-Williams friction loss resistance coefficient R per foot of pipe (psi / (ft · gpm^1.85)).
    /// p_f = R * Q^1.85
    /// </summary>
    public static double FrictionFactorPerFtIp(double cFactor, double internalDiameterIn)
    {
        if (cFactor <= 0 || internalDiameterIn <= 0)
            throw new ArgumentOutOfRangeException("C-factor and internal diameter must be positive.");

        return 4.52 / (Math.Pow(cFactor, HazenWilliamsExponent) * Math.Pow(internalDiameterIn, DiameterExponent));
    }

    /// <summary>
    /// Friction loss per foot of pipe (psi/ft) — NFPA 13 §28.2.2.1.1:
    /// p = 4.52 * Q^1.85 / (C^1.85 * d^4.87)
    /// </summary>
    public static double FrictionLossPerFtIp(double flowGpm, double cFactor, double internalDiameterIn)
    {
        double q = Math.Abs(flowGpm);
        if (q <= 0) return 0.0;
        return FrictionFactorPerFtIp(cFactor, internalDiameterIn) * Math.Pow(q, HazenWilliamsExponent);
    }

    /// <summary>
    /// Total friction loss (psi) over a total effective length (straight + equivalent fitting length) in ft.
    /// </summary>
    public static double TotalFrictionLossIp(double flowGpm, double totalLengthFt, double cFactor, double internalDiameterIn)
    {
        if (totalLengthFt <= 0 || flowGpm == 0) return 0.0;
        return FrictionLossPerFtIp(flowGpm, cFactor, internalDiameterIn) * totalLengthFt;
    }

    /// <summary>
    /// SI metric friction loss per meter (bar/m) — NFPA 13 §28.2.2.1.1 metric formula:
    /// p_m = 6.05 × 10^5 * Q_m^1.85 / (C^1.85 * d_m^4.87)
    /// where Q_m is in L/min and d_m is in mm.
    /// </summary>
    public static double FrictionLossPerMeterSi(double flowLpm, double cFactor, double internalDiameterMm)
    {
        double q = Math.Abs(flowLpm);
        if (q <= 0) return 0.0;
        if (cFactor <= 0 || internalDiameterMm <= 0)
            throw new ArgumentOutOfRangeException("C-factor and internal diameter must be positive.");

        return 6.05e5 * Math.Pow(q, HazenWilliamsExponent)
               / (Math.Pow(cFactor, HazenWilliamsExponent) * Math.Pow(internalDiameterMm, DiameterExponent));
    }

    /// <summary>
    /// Flow velocity in ft/s: V = 0.4085 * Q / d² (Q in gpm, d in in).
    /// </summary>
    public static double VelocityFps(double flowGpm, double internalDiameterIn)
    {
        if (internalDiameterIn <= 0) return 0.0;
        return 0.4085 * Math.Abs(flowGpm) / (internalDiameterIn * internalDiameterIn);
    }

    /// <summary>
    /// Flow velocity in m/s: V = 21.22 * Q / d² (Q in L/min, d in mm).
    /// </summary>
    public static double VelocityMps(double flowLpm, double internalDiameterMm)
    {
        if (internalDiameterMm <= 0) return 0.0;
        return 21.22 * Math.Abs(flowLpm) / (internalDiameterMm * internalDiameterMm);
    }

    /// <summary>
    /// Velocity pressure in psi: Pv = 0.001123 * Q² / d⁴ (NFPA 13 §28.2.2.2).
    /// </summary>
    public static double VelocityPressurePsi(double flowGpm, double internalDiameterIn)
    {
        if (internalDiameterIn <= 0) return 0.0;
        double d2 = internalDiameterIn * internalDiameterIn;
        double q = Math.Abs(flowGpm);
        return 0.001123 * q * q / (d2 * d2);
    }

    /// <summary>
    /// Elevation pressure difference in psi: Pe = 0.433 * Δh (ft).
    /// </summary>
    public static double ElevationPressurePsi(double deltaHeightFt) =>
        UnitConverter.PsiPerFtHead * deltaHeightFt;

    /// <summary>
    /// Sprinkler discharge flow (gpm): Q = K * √P (P in psi).
    /// </summary>
    public static double SprinklerFlowGpm(double kFactor, double pressurePsi)
    {
        if (kFactor <= 0 || pressurePsi <= 0) return 0.0;
        return kFactor * Math.Sqrt(pressurePsi);
    }

    /// <summary>
    /// Required sprinkler pressure (psi): P = (Q / K)².
    /// </summary>
    public static double RequiredPressureForFlowPsi(double flowGpm, double kFactor)
    {
        if (kFactor <= 0 || flowGpm <= 0) return 0.0;
        double ratio = flowGpm / kFactor;
        return ratio * ratio;
    }

    /// <summary>
    /// Minimum discharge flow for a sprinkler covering coverageAreaSqFt at designDensity (gpm/ft²),
    /// ensuring at least K * √minPressurePsi.
    /// </summary>
    public static double MinimumSprinklerFlowGpm(
        double densityGpmPerSqFt,
        double coverageAreaSqFt,
        double kFactor,
        double minPressurePsi = 7.0)
    {
        double byDensity = densityGpmPerSqFt * coverageAreaSqFt;
        double byMinPressure = SprinklerFlowGpm(kFactor, minPressurePsi);
        return Math.Max(byDensity, byMinPressure);
    }
}
