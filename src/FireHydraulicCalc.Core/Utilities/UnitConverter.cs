namespace FireHydraulicCalc.Core.Utilities;

/// <summary>
/// Exact conversion utilities between US Customary (IP) and SI Metric units
/// used in NFPA fire protection hydraulic calculations.
/// </summary>
public static class UnitConverter
{
    public const double LpmPerGpm = 3.785411784;
    public const double PsiPerBar = 14.5037738;
    public const double BarPerPsi = 1.0 / PsiPerBar;          // 0.0689475729
    public const double KpaPerPsi = 6.89475729;
    public const double FtPerMeter = 3.280839895;
    public const double MeterPerFt = 0.3048;
    public const double MmPerInch = 25.4;
    public const double SqMeterPerSqFt = 0.09290304;
    public const double FtHeadPerPsi = 2.3066587;             // standard water at 60°F (0.4335 psi/ft)
    public const double PsiPerFtHead = 0.433;                 // NFPA 13 standard constant
    public const double BarPerMeterHead = 0.0980665;
    public const double MmPerMinPerGpmPerSqFt = 40.7458;      // 1 gpm/ft² = 40.746 mm/min (L/min/m²)
    public const double MetricKPerIpK = 14.4167;              // L/(min·bar^0.5) per gpm/psi^0.5
    public const double KwPerHp = 0.745699872;

    // Flow
    public static double GpmToLpm(double gpm) => gpm * LpmPerGpm;
    public static double LpmToGpm(double lpm) => lpm / LpmPerGpm;

    // Pressure
    public static double PsiToBar(double psi) => psi * BarPerPsi;
    public static double BarToPsi(double bar) => bar * PsiPerBar;
    public static double PsiToKpa(double psi) => psi * KpaPerPsi;
    public static double PsiToMetersHead(double psi) => psi / PsiPerFtHead * MeterPerFt;
    public static double MetersHeadToPsi(double meters) => meters * FtPerMeter * PsiPerFtHead;

    // Length & Diameter
    public static double FtToMeters(double ft) => ft * MeterPerFt;
    public static double MetersToFt(double m) => m * FtPerMeter;
    public static double InchesToMm(double inches) => inches * MmPerInch;
    public static double MmToInches(double mm) => mm / MmPerInch;

    // Area
    public static double SqFtToSqM(double sqFt) => sqFt * SqMeterPerSqFt;
    public static double SqMToSqFt(double sqM) => sqM / SqMeterPerSqFt;

    // Velocity
    public static double FpsToMps(double fps) => fps * MeterPerFt;
    public static double MpsToFps(double mps) => mps * FtPerMeter;

    // Density (gpm/ft² <-> mm/min = L/min/m²)
    public static double GpmPerSqFtToMmPerMin(double densityIp) => densityIp * MmPerMinPerGpmPerSqFt;
    public static double MmPerMinToGpmPerSqFt(double densitySi) => densitySi / MmPerMinPerGpmPerSqFt;

    // Sprinkler K-factor
    public static double KIpToKMetric(double kIp) => kIp * MetricKPerIpK;
    public static double KMetricToKIp(double kMetric) => kMetric / MetricKPerIpK;

    // Power
    public static double HpToKw(double hp) => hp * KwPerHp;
    public static double KwToHp(double kw) => kw / KwPerHp;
}
