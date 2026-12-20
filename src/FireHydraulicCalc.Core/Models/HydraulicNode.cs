namespace FireHydraulicCalc.Core.Models;

/// <summary>
/// Represents a hydraulic node (junction, sprinkler head, FHC, hydrant, or water supply source).
/// Coordinates and elevation are stored internally in feet (IP).
/// </summary>
public class HydraulicNode
{
    public string Id { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public NodeType NodeType { get; set; } = NodeType.Junction;

    /// <summary>Optional Revit ElementId (64-bit integer in Revit 2024+).</summary>
    public long? RevitElementId { get; set; }

    /// <summary>Node elevation above datum in feet (IP).</summary>
    public double ElevationFt { get; set; }

    /// <summary>3D coordinates in feet for spatial visualization and remote area grouping.</summary>
    public double XFt { get; set; }
    public double YFt { get; set; }

    /// <summary>Sprinkler / nozzle discharge K-factor in gpm/sqrt(psi).</summary>
    public double KFactor { get; set; } = 5.6;

    /// <summary>Protection coverage area per sprinkler in ft² (As).</summary>
    public double CoverageAreaSqFt { get; set; } = 130.0;

    /// <summary>Fixed flow demand in gpm (used for FHC, hydrants, or fixed hose nodes).</summary>
    public double FixedFlowGpm { get; set; }

    /// <summary>Minimum required residual pressure in psi (e.g., 7 psi sprinkler, 100 psi Class I FHC, 20 psi hydrant).</summary>
    public double MinResidualPressurePsi { get; set; } = 7.0;

    /// <summary>Whether this node is currently selected as flowing/active in the design demand calculation.</summary>
    public bool IsActiveInDemand { get; set; }

    /// <summary>Optional zone/floor tag (e.g., "Level 3 - Zone A", "Yard Loop").</summary>
    public string ZoneName { get; set; } = "Default";

    public override string ToString() => string.IsNullOrWhiteSpace(Label) ? Id : $"{Id} ({Label})";
}
