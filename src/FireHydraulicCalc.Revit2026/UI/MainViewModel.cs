using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Autodesk.Revit.UI;
using FireHydraulicCalc.Core.Engine;
using FireHydraulicCalc.Core.Models;
using FireHydraulicCalc.Core.Reporting;
using FireHydraulicCalc.Core.Standards;
using FireHydraulicCalc.Core.Utilities;
using FireHydraulicCalc.Revit2026.Revit;
using Microsoft.Win32;

namespace FireHydraulicCalc.Revit2026.UI;

/// <summary>
/// Full MVVM ViewModel driving the Fire Fighting Hydraulic Calculator WPF UI.
/// Supports Revit 2026 live model sync, pipe material & NFPA code selection,
/// sprinkler / FHC / hydrant demand modeling, pump sizing, highlighting, and report export.
/// </summary>
public class MainViewModel : INotifyPropertyChanged
{
    private readonly UIDocument? _uiDoc;
    private readonly DemandCalculator _calculator = new();

    private HydraulicNetwork _currentNetwork;
    private HydraulicCalculationResult? _lastResult;
    private string _statusMessage = "Ready. Load from Revit model or run a sample network.";
    private int _selectedTabIndex;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? ResultUpdated;

    public MainViewModel(UIDocument? uiDoc = null)
    {
        _uiDoc = uiDoc;
        _currentNetwork = SampleNetworks.CreateOfficeLightHazardTree();

        LoadCollectionsFromNetwork();

        CalculateCommand = new RelayCommand(_ => ExecuteCalculate());
        ReadFromRevitCommand = new RelayCommand(_ => ExecuteReadFromRevit(false), _ => _uiDoc != null);
        ReadSelectionCommand = new RelayCommand(_ => ExecuteReadFromRevit(true), _ => _uiDoc != null);
        LoadOfficeSampleCommand = new RelayCommand(_ => LoadSample(SampleNetworks.CreateOfficeLightHazardTree()));
        LoadWarehouseSampleCommand = new RelayCommand(_ => LoadSample(SampleNetworks.CreateWarehouseLoopedGrid()));
        HighlightInRevitCommand = new RelayCommand(_ => ExecuteHighlight(), _ => _uiDoc != null && LastResult != null);
        WriteParamsCommand = new RelayCommand(_ => ExecuteWriteParams(), _ => _uiDoc != null && LastResult != null);
        ExportHtmlCommand = new RelayCommand(_ => ExecuteExport(false), _ => LastResult != null);
        ExportCsvCommand = new RelayCommand(_ => ExecuteExport(true), _ => LastResult != null);

        // Compute initial sample preview so the user immediately sees KPIs and curve
        ExecuteCalculate();
    }

    // --- Lookup lists for ComboBoxes ---
    public IReadOnlyList<UnitSystem> UnitSystems { get; } = Enum.GetValues<UnitSystem>();
    public IReadOnlyList<NfpaCode> NfpaCodes { get; } = Enum.GetValues<NfpaCode>();
    public IReadOnlyList<PipeMaterialSpec> PipeMaterials { get; } = PipeMaterialLibrary.AllMaterials;
    public IReadOnlyList<HazardCodePreset> HazardPresets { get; } = NfpaCodeDatabase.AllHazards;
    public IReadOnlyList<StandpipeCodePreset> StandpipePresets { get; } = NfpaCodeDatabase.AllStandpipes;
    public IReadOnlyList<SprinklerSystemType> SystemTypes { get; } = Enum.GetValues<SprinklerSystemType>();
    public IReadOnlyList<NetworkTopologyMode> SolverModes { get; } = Enum.GetValues<NetworkTopologyMode>();
    public IReadOnlyList<PumpDriverType> PumpDrivers { get; } = Enum.GetValues<PumpDriverType>();
    public IReadOnlyList<double> StandardKFactors { get; } = NfpaCodeDatabase.StandardSprinklerKFactors;

    // --- Observable grids ---
    public ObservableCollection<HydraulicNode> Nodes { get; } = new();
    public ObservableCollection<HydraulicPipe> Pipes { get; } = new();
    public ObservableCollection<PipeResult> PipeResults { get; } = new();
    public ObservableCollection<NodeResult> NodeResults { get; } = new();
    public ObservableCollection<DiagnosticMessage> Diagnostics { get; } = new();

    // --- Commands ---
    public ICommand CalculateCommand { get; }
    public ICommand ReadFromRevitCommand { get; }
    public ICommand ReadSelectionCommand { get; }
    public ICommand LoadOfficeSampleCommand { get; }
    public ICommand LoadWarehouseSampleCommand { get; }
    public ICommand HighlightInRevitCommand { get; }
    public ICommand WriteParamsCommand { get; }
    public ICommand ExportHtmlCommand { get; }
    public ICommand ExportCsvCommand { get; }

    public DesignCriteria Criteria => _currentNetwork.Criteria;
    public WaterSupplyData WaterSupply => _currentNetwork.WaterSupply;

    public HydraulicCalculationResult? LastResult
    {
        get => _lastResult;
        private set
        {
            _lastResult = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasResult));
            RefreshSummaryStrings();
        }
    }

    public bool HasResult => _lastResult != null;

    public string StatusMessage
    {
        get => _statusMessage;
        set { _statusMessage = value; OnPropertyChanged(); }
    }

    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set { _selectedTabIndex = value; OnPropertyChanged(); }
    }

    // --- Design Criteria Proxy Properties ---
    public string ProjectName
    {
        get => Criteria.ProjectName;
        set { Criteria.ProjectName = value; OnPropertyChanged(); }
    }

    public UnitSystem DisplayUnits
    {
        get => Criteria.DisplayUnits;
        set
        {
            Criteria.DisplayUnits = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FlowUnitLabel));
            OnPropertyChanged(nameof(PressureUnitLabel));
            RefreshSummaryStrings();
            ResultUpdated?.Invoke();
        }
    }

    public string FlowUnitLabel => DisplayUnits == UnitSystem.SI ? "L/min" : "gpm";
    public string PressureUnitLabel => DisplayUnits == UnitSystem.SI ? "bar" : "psi";

    public NfpaCode PrimaryCode
    {
        get => Criteria.PrimaryCode;
        set { Criteria.PrimaryCode = value; OnPropertyChanged(); }
    }

    public PipeMaterialType SelectedPipeMaterial
    {
        get => Criteria.DefaultPipeMaterial;
        set
        {
            Criteria.DefaultPipeMaterial = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DefaultCFactorText));
        }
    }

    public string DefaultCFactorText =>
        $"C = {PipeMaterialLibrary.GetCFactor(SelectedPipeMaterial):0}  ({PipeMaterialLibrary.GetSpec(SelectedPipeMaterial).StandardReference})";

    public HazardClass SelectedHazardClass
    {
        get => Criteria.HazardClass;
        set
        {
            NfpaCodeDatabase.ApplyHazardPreset(Criteria, value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(DesignDensityGpmPerSqFt));
            OnPropertyChanged(nameof(DesignAreaSqFt));
            OnPropertyChanged(nameof(CoveragePerSprinklerSqFt));
            OnPropertyChanged(nameof(DurationMinutes));
            OnPropertyChanged(nameof(HazardDescription));
        }
    }

    public string HazardDescription => NfpaCodeDatabase.GetHazardPreset(SelectedHazardClass).Examples;

    public SprinklerSystemType SystemType
    {
        get => Criteria.SystemType;
        set
        {
            Criteria.SystemType = value;
            if (value == SprinklerSystemType.DryPipe && SelectedPipeMaterial == PipeMaterialType.BlackSteelSch40_Wet)
                SelectedPipeMaterial = PipeMaterialType.BlackSteelSch40_Dry;
            OnPropertyChanged();
        }
    }

    public double DesignDensityGpmPerSqFt
    {
        get => Criteria.DesignDensityGpmPerSqFt;
        set { Criteria.DesignDensityGpmPerSqFt = value; OnPropertyChanged(); }
    }

    public double DesignAreaSqFt
    {
        get => Criteria.DesignAreaSqFt;
        set { Criteria.DesignAreaSqFt = value; OnPropertyChanged(); }
    }

    public double CoveragePerSprinklerSqFt
    {
        get => Criteria.CoveragePerSprinklerSqFt;
        set { Criteria.CoveragePerSprinklerSqFt = value; OnPropertyChanged(); }
    }

    public double DefaultSprinklerKFactor
    {
        get => Criteria.DefaultSprinklerKFactor;
        set { Criteria.DefaultSprinklerKFactor = value; OnPropertyChanged(); }
    }

    public double MinSprinklerPressurePsi
    {
        get => Criteria.MinSprinklerPressurePsi;
        set { Criteria.MinSprinklerPressurePsi = value; OnPropertyChanged(); }
    }

    public bool ApplyDrySystemAreaIncrease
    {
        get => Criteria.ApplyDrySystemAreaIncrease;
        set { Criteria.ApplyDrySystemAreaIncrease = value; OnPropertyChanged(); }
    }

    public bool IncludeFhcStandpipe
    {
        get => Criteria.IncludeFhcStandpipe;
        set { Criteria.IncludeFhcStandpipe = value; OnPropertyChanged(); }
    }

    public StandpipeClass StandpipeClass
    {
        get => Criteria.StandpipeClass;
        set
        {
            Criteria.StandpipeClass = value;
            var preset = NfpaCodeDatabase.GetStandpipePreset(value);
            if (preset.MinResidualPressurePsi > 0)
                Criteria.FhcMinResidualPressurePsi = preset.MinResidualPressurePsi;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FhcMinResidualPressurePsi));
        }
    }

    public int NumberOfStandpipes
    {
        get => Criteria.NumberOfStandpipes;
        set { Criteria.NumberOfStandpipes = Math.Max(1, value); OnPropertyChanged(); }
    }

    public bool IsBuildingFullySprinklered
    {
        get => Criteria.IsBuildingFullySprinklered;
        set { Criteria.IsBuildingFullySprinklered = value; OnPropertyChanged(); }
    }

    public double FhcMinResidualPressurePsi
    {
        get => Criteria.FhcMinResidualPressurePsi;
        set { Criteria.FhcMinResidualPressurePsi = value; OnPropertyChanged(); }
    }

    public bool IncludeFireHydrant
    {
        get => Criteria.IncludeFireHydrant;
        set { Criteria.IncludeFireHydrant = value; OnPropertyChanged(); }
    }

    public int NumberOfFlowingHydrants
    {
        get => Criteria.NumberOfFlowingHydrants;
        set { Criteria.NumberOfFlowingHydrants = Math.Max(1, value); OnPropertyChanged(); }
    }

    public double FlowPerHydrantGpm
    {
        get => Criteria.FlowPerHydrantGpm;
        set { Criteria.FlowPerHydrantGpm = Math.Max(0, value); OnPropertyChanged(); }
    }

    public double HydrantMinResidualPressurePsi
    {
        get => Criteria.HydrantMinResidualPressurePsi;
        set { Criteria.HydrantMinResidualPressurePsi = Math.Max(20, value); OnPropertyChanged(); }
    }

    public int DurationMinutes
    {
        get => Criteria.DurationMinutes;
        set { Criteria.DurationMinutes = Math.Max(15, value); OnPropertyChanged(); }
    }

    public double SafetyMarginPsi
    {
        get => Criteria.SafetyMarginPsi;
        set { Criteria.SafetyMarginPsi = Math.Max(0, value); OnPropertyChanged(); }
    }

    public double StaticPressurePsi
    {
        get => WaterSupply.StaticPressurePsi;
        set { WaterSupply.StaticPressurePsi = value; OnPropertyChanged(); }
    }

    public double ResidualPressurePsi
    {
        get => WaterSupply.ResidualPressurePsi;
        set { WaterSupply.ResidualPressurePsi = value; OnPropertyChanged(); }
    }

    public double TestFlowGpm
    {
        get => WaterSupply.TestFlowGpm;
        set { WaterSupply.TestFlowGpm = value; OnPropertyChanged(); }
    }

    public bool HasCitySupplyTest
    {
        get => WaterSupply.HasCitySupplyTest;
        set { WaterSupply.HasCitySupplyTest = value; OnPropertyChanged(); }
    }

    public double PumpEfficiency
    {
        get => Criteria.PumpEfficiency;
        set { Criteria.PumpEfficiency = Math.Clamp(value, 0.30, 0.95); OnPropertyChanged(); }
    }

    public PumpDriverType PumpDriverType
    {
        get => Criteria.PumpDriverType;
        set { Criteria.PumpDriverType = value; OnPropertyChanged(); }
    }

    public NetworkTopologyMode SolverMode
    {
        get => Criteria.SolverMode;
        set { Criteria.SolverMode = value; OnPropertyChanged(); }
    }

    // --- Formatted KPI Display Properties ---
    public string TotalFlowDisplay { get; private set; } = "—";
    public string RequiredPressureDisplay { get; private set; } = "—";
    public string RemoteNodeDisplay { get; private set; } = "—";
    public string SupplyStatusDisplay { get; private set; } = "—";
    public string SprinklerFlowDisplay { get; private set; } = "—";
    public string FhcFlowDisplay { get; private set; } = "—";
    public string HydrantFlowDisplay { get; private set; } = "—";
    public string PumpRatingDisplay { get; private set; } = "—";
    public string PumpPowerDisplay { get; private set; } = "—";
    public string JockeyPumpDisplay { get; private set; } = "—";
    public string TankVolumeDisplay { get; private set; } = "—";
    public string CriticalPathSummary { get; private set; } = "—";
    public string SolverSummary { get; private set; } = "—";

    private void RefreshSummaryStrings()
    {
        if (_lastResult == null) return;
        bool si = DisplayUnits == UnitSystem.SI;
        string F(double gpm) => si ? $"{UnitConverter.GpmToLpm(gpm):0.0} L/min" : $"{gpm:0.0} gpm";
        string P(double psi) => si ? $"{UnitConverter.PsiToBar(psi):0.00} bar" : $"{psi:0.00} psi";

        TotalFlowDisplay = F(_lastResult.TotalSystemDemandFlowGpm);
        RequiredPressureDisplay = P(_lastResult.FinalRequiredSourcePressurePsi);
        RemoteNodeDisplay = $"{_lastResult.RemoteArea.MostRemoteNodeId} ({_lastResult.RemoteArea.MostRemoteNodeType})";
        SupplyStatusDisplay = _lastResult.CitySupplyAdequate
            ? $"ADEQUATE (+{P(_lastResult.PressureSurplusOrDeficitPsi)})"
            : $"PUMP REQ ({P(_lastResult.PressureSurplusOrDeficitPsi)})";

        SprinklerFlowDisplay = F(_lastResult.SprinklerFlowGpm);
        FhcFlowDisplay = F(_lastResult.InsideHoseFlowGpm);
        HydrantFlowDisplay = F(_lastResult.OutsideHoseFlowGpm);

        var ps = _lastResult.PumpSizing;
        PumpRatingDisplay = si
            ? $"{UnitConverter.GpmToLpm(ps.StandardNfpa20RatingGpm):0} L/min @ {UnitConverter.PsiToBar(ps.RatedHeadPsi):0.0} bar"
            : $"{ps.StandardNfpa20RatingGpm:0} gpm @ {ps.RatedHeadPsi:0.0} psi";
        PumpPowerDisplay = $"{ps.BrakeHorsepowerHp:0.0} HP ({ps.MotorPowerKw:0.0} kW) — Churn ≤ {P(ps.MaxChurnHeadPsi)}";
        JockeyPumpDisplay = si
            ? $"{UnitConverter.GpmToLpm(ps.JockeyPumpFlowGpm):0.0} L/min @ {UnitConverter.PsiToBar(ps.JockeyPumpHeadPsi):0.0} bar"
            : $"{ps.JockeyPumpFlowGpm:0.0} gpm @ {ps.JockeyPumpHeadPsi:0.0} psi";
        TankVolumeDisplay = si
            ? $"{ps.TankVolumeCubicMeters:0.0} m³ ({ps.DurationMinutes} min)"
            : $"{ps.TankVolumeUsGallons:N0} US gal ({ps.DurationMinutes} min)";

        CriticalPathSummary = _lastResult.RemoteArea.CriticalPathNodeIds.Count > 0
            ? string.Join(" → ", _lastResult.RemoteArea.CriticalPathNodeIds)
            : "—";
        SolverSummary = $"{_lastResult.SolverMethodUsed} | {_lastResult.Iterations} iterations | Max balance error: {_lastResult.MaxBalanceErrorPsi:0.000} psi";

        OnPropertyChanged(nameof(TotalFlowDisplay));
        OnPropertyChanged(nameof(RequiredPressureDisplay));
        OnPropertyChanged(nameof(RemoteNodeDisplay));
        OnPropertyChanged(nameof(SupplyStatusDisplay));
        OnPropertyChanged(nameof(SprinklerFlowDisplay));
        OnPropertyChanged(nameof(FhcFlowDisplay));
        OnPropertyChanged(nameof(HydrantFlowDisplay));
        OnPropertyChanged(nameof(PumpRatingDisplay));
        OnPropertyChanged(nameof(PumpPowerDisplay));
        OnPropertyChanged(nameof(JockeyPumpDisplay));
        OnPropertyChanged(nameof(TankVolumeDisplay));
        OnPropertyChanged(nameof(CriticalPathSummary));
        OnPropertyChanged(nameof(SolverSummary));
    }

    private void LoadSample(HydraulicNetwork sample)
    {
        _currentNetwork = sample;
        LoadCollectionsFromNetwork();
        NotifyAllCriteriaProperties();
        ExecuteCalculate();
        StatusMessage = $"Loaded sample network: {sample.Name}";
    }

    private void LoadCollectionsFromNetwork()
    {
        Nodes.Clear();
        foreach (var n in _currentNetwork.Nodes) Nodes.Add(n);
        Pipes.Clear();
        foreach (var p in _currentNetwork.Pipes) Pipes.Add(p);
    }

    private void SyncCollectionsBackToNetwork()
    {
        _currentNetwork.Nodes = Nodes.ToList();
        _currentNetwork.Pipes = Pipes.ToList();
    }

    private void ExecuteCalculate()
    {
        try
        {
            SyncCollectionsBackToNetwork();
            if (_currentNetwork.Nodes.Count == 0 || _currentNetwork.Pipes.Count == 0)
            {
                StatusMessage = "Cannot calculate: network has no nodes or pipes.";
                return;
            }

            var result = _calculator.Calculate(_currentNetwork);
            LastResult = result;
            App.LastCalculationResult = result;

            PipeResults.Clear();
            foreach (var pr in result.PipeResults) PipeResults.Add(pr);

            NodeResults.Clear();
            foreach (var nr in result.NodeResults) NodeResults.Add(nr);

            Diagnostics.Clear();
            foreach (var d in result.Diagnostics) Diagnostics.Add(d);

            StatusMessage = $"Calculated OK ({result.SolverMethodUsed}). Most remote: {result.RemoteArea.MostRemoteNodeId} | Demand: {TotalFlowDisplay} @ {RequiredPressureDisplay}.";
            ResultUpdated?.Invoke();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Calculation error: {ex.Message}";
        }
    }

    private void ExecuteReadFromRevit(bool selectedOnly)
    {
        if (_uiDoc == null) return;
        try
        {
            var builder = new RevitNetworkBuilder();
            var selIds = selectedOnly ? _uiDoc.Selection.GetElementIds() : null;
            var extraction = builder.BuildFromActiveDocument(_uiDoc.Document, Criteria, selectedOnly, selIds);

            if (extraction.PipesExtracted == 0)
            {
                StatusMessage = extraction.Notes.FirstOrDefault() ?? "No fire protection pipes extracted from Revit.";
                return;
            }

            _currentNetwork = extraction.Network;
            LoadCollectionsFromNetwork();
            ExecuteCalculate();

            StatusMessage = $"Extracted {extraction.PipesExtracted} pipes, {extraction.FittingsMapped} fittings, " +
                            $"{extraction.SprinklersExtracted} sprinklers, {extraction.FhcExtracted} FHC, {extraction.HydrantsExtracted} hydrants from Revit.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Revit extraction failed: {ex.Message}";
        }
    }

    private void ExecuteHighlight()
    {
        if (_uiDoc == null || LastResult == null) return;
        try
        {
            int count = RevitViewHighlighter.HighlightCriticalPath(_uiDoc.Document, _uiDoc.Document.ActiveView, LastResult);
            StatusMessage = $"Highlighted {count} element(s) on the most remote path in active Revit view.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Highlight error: {ex.Message}";
        }
    }

    private void ExecuteWriteParams()
    {
        if (_uiDoc == null || LastResult == null) return;
        try
        {
            int count = RevitParameterWriter.WriteResultsToModel(_uiDoc.Document, LastResult);
            StatusMessage = $"Updated hydraulic parameters/comments on {count} Revit element(s).";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Write parameter error: {ex.Message}";
        }
    }

    private void ExecuteExport(bool csv)
    {
        if (LastResult == null) return;
        var dlg = new SaveFileDialog
        {
            Title = csv ? "Export CSV Hydraulic Summary" : "Export HTML Engineering Report",
            Filter = csv ? "CSV Spreadsheet (*.csv)|*.csv" : "HTML Report (*.html)|*.html",
            FileName = $"FireHydraulicReport_{DateTime.Now:yyyyMMdd_HHmm}.{(csv ? "csv" : "html")}"
        };

        if (dlg.ShowDialog() != true) return;
        string content = csv
            ? EliteReportExporter.GenerateCsvExport(LastResult)
            : EliteReportExporter.GenerateHtmlReport(LastResult, DisplayUnits);
        File.WriteAllText(dlg.FileName, content);
        StatusMessage = $"Exported report: {dlg.FileName}";
    }

    private void NotifyAllCriteriaProperties()
    {
        OnPropertyChanged(nameof(ProjectName));
        OnPropertyChanged(nameof(DisplayUnits));
        OnPropertyChanged(nameof(PrimaryCode));
        OnPropertyChanged(nameof(SelectedPipeMaterial));
        OnPropertyChanged(nameof(DefaultCFactorText));
        OnPropertyChanged(nameof(SelectedHazardClass));
        OnPropertyChanged(nameof(HazardDescription));
        OnPropertyChanged(nameof(SystemType));
        OnPropertyChanged(nameof(DesignDensityGpmPerSqFt));
        OnPropertyChanged(nameof(DesignAreaSqFt));
        OnPropertyChanged(nameof(CoveragePerSprinklerSqFt));
        OnPropertyChanged(nameof(DefaultSprinklerKFactor));
        OnPropertyChanged(nameof(MinSprinklerPressurePsi));
        OnPropertyChanged(nameof(IncludeFhcStandpipe));
        OnPropertyChanged(nameof(StandpipeClass));
        OnPropertyChanged(nameof(NumberOfStandpipes));
        OnPropertyChanged(nameof(IncludeFireHydrant));
        OnPropertyChanged(nameof(NumberOfFlowingHydrants));
        OnPropertyChanged(nameof(FlowPerHydrantGpm));
        OnPropertyChanged(nameof(StaticPressurePsi));
        OnPropertyChanged(nameof(ResidualPressurePsi));
        OnPropertyChanged(nameof(TestFlowGpm));
        OnPropertyChanged(nameof(DurationMinutes));
        OnPropertyChanged(nameof(SafetyMarginPsi));
        OnPropertyChanged(nameof(SolverMode));
    }

    protected void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}
