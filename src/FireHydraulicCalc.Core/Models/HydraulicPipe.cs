namespace FireHydraulicCalc.Core.Models;

/// <summary>
/// Fitting count attached to a pipe segment for NFPA 13 equivalent length calculation.
/// </summary>
public class FittingEntry
{
    public FittingType Type { get; set; }
    public int Quantity { get; set; } = 1;
}

/// <summary>
/// Represents a single pipe segment connecting two nodes in the fire protection network.
/// Dimensions are stored internally in IP units (length in ft, diameter in inches).
/// </summary>
public class HydraulicPipe
{
    public string Id { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string StartNodeId { get; set; } = string.Empty;
    public string EndNodeId { get; set; } = string.Empty;

    /// <summary>Optional Revit ElementId (64-bit integer in Revit 2024+).</summary>
    public long? RevitElementId { get; set; }

    /// <summary>Nominal pipe size in inches (e.g. 1, 1.25, 1.5, 2, 2.5, 3, 4, 6, 8).</summary>
    public double NominalDiameterIn { get; set; } = 2.0;

    /// <summary>Actual internal diameter in inches. If null, resolved from PipeMaterialLibrary.</summary>
    public double? InternalDiameterOverrideIn { get; set; }

    /// <summary>Straight physical pipe length in feet.</summary>
    public double LengthFt { get; set; } = 10.0;

    /// <summary>Optional override for pipe material. If null, uses network default material.</summary>
    public PipeMaterialType? MaterialOverride { get; set; }

    /// <summary>Optional override for Hazen-Williams C-factor. If null, uses material C-factor.</summary>
    public double? CFactorOverride { get; set; }

    /// <summary>Fittings located on this pipe segment (for equivalent length loss).</summary>
    public List<FittingEntry> Fittings { get; set; } = new();

    /// <summary>Additional user-specified equivalent length (ft), e.g., backflow preventer or strainer.</summary>
    public double AdditionalEquivalentLengthFt { get; set; }

    /// <summary>Fixed device pressure loss (psi), e.g., alarm valve/PRV/backflow preventer curve loss.</summary>
    public double FixedDeviceLossPsi { get; set; }

    /// <summary>Revit element IDs of fittings associated with this segment (for highlighting).</summary>
    public List<long> RevitFittingElementIds { get; set; } = new();

    /// <summary>Optional grouping tag (e.g., "Branch Line", "Cross Main", "Riser", "Underground").</summary>
    public string PipeRole { get; set; } = "Pipe";

    public override string ToString() => $"{Id}: {StartNodeId} → {EndNodeId} ({NominalDiameterIn:0.##}\", {LengthFt:0.0} ft)";
}
