# FireHydraulicCalc — Revit 2026 Fire Fighting Hydraulic Calculator Add-in

A complete C# (.NET 8) **Revit 2026 Add-in** that performs **Elite Fire–style** hydraulic calculations for **most remote demand (flow & pressure)** across fire fighting systems, with a modern WPF UI to select **pipe type/material**, **NFPA code & hazard class**, **sprinklers**, **FHC / standpipes**, **fire hydrants**, **water supply curve analysis**, and **NFPA 20 fire pump sizing**.

---

## Solution Structure

```
FireHydraulicCalc/
├── FireHydraulicCalc.sln
├── Directory.Build.props
├── src/
│   ├── FireHydraulicCalc.Core/          # Cross-platform .NET 8 hydraulic engine (zero Revit dependency)
│   │   ├── Models/                      # Enums, HydraulicNode, HydraulicPipe, Network, Results
│   │   ├── Standards/                   # PipeMaterialLibrary, NfpaFittingTable, NfpaCodeDatabase
│   │   ├── Engine/                      # HazenWilliams, HydraulicSolver (Tree + Hardy Cross), RemoteDemandFinder, DemandCalculator
│   │   ├── Reporting/                   # EliteReportExporter (HTML w/ N^1.85 SVG + CSV), SampleNetworks
│   │   └── Utilities/                   # UnitConverter (IP <-> SI)
│   └── FireHydraulicCalc.Revit2026/     # Revit 2026 Add-in (net8.0-windows, WPF, x64)
│       ├── FireHydraulicCalc.Revit2026.addin
│       ├── App.cs                       # Ribbon Tab: "Fire Hydraulics"
│       ├── Commands/                    # HydraulicCalc, HighlightRemote, ResetHighlight, ExportReport
│       ├── Revit/                       # RevitNetworkBuilder, RevitParameterWriter, RevitViewHighlighter
│       ├── UI/                          # MainWindow.xaml(.cs) w/ live N^1.85 chart, MainViewModel, RelayCommand
│       └── Resources/                   # Runtime ribbon IconGenerator
└── tests/
    └── FireHydraulicCalc.Core.Tests/    # xUnit verification suite
```

---

## Key Features

### 1. NFPA Codes & Standards Built-In
- **NFPA 13** (Automatic Sprinklers): Light Hazard, Ordinary Hazard Group 1 & 2, Extra Hazard Group 1 & 2, Custom/AHJ; Density/Area method, K-factor discharge (`Q = K√P`), minimum 7 psi end-head check, dry-system +30% area increase option, velocity warnings (>20 ft/s warning, >32 ft/s critical).
- **NFPA 14** (Standpipes / FHC): Class I (2½"), Class II (1½"), Class III (Combined); riser flow capping (1,000 gpm sprinklered / 1,250 gpm unsprinklered), minimum residual pressure (100 psi / 65 psi), PRV check (>175 psi static).
- **NFPA 24** (Private Fire Service Mains / Hydrants): Flowing hydrant count, per-hydrant flow, residual pressure check (≥20 psi), combined outside hose allowance.
- **NFPA 20 / 22** (Fire Pump & Tank Sizing): Next standard NFPA 20 rated capacity, churn pressure limit (≤140%), overload check (150% flow @ ≥65% head), jockey pump sizing, WHP / BHP / kW power, dedicated storage tank volume.

### 2. Pipe Material Library & Fitting Equivalent Lengths
Selectable directly from the UI (with per-pipe override support):
- Black Steel Sch 40 (Wet `C=120`, Dry `C=100`) & Sch 10 (Wet `C=120`)
- Galvanized Steel Sch 40 (Wet `C=120`, Dry `C=100`)
- CPVC BlazeMaster SDR 13.5 (`C=150`)
- Copper Tube Type L & Type M (`C=150`)
- Ductile Iron Cement-Lined (`C=140`) & Unlined (`C=100`)
- HDPE DR-11 Underground Main (`C=150`)

Fitting losses follow **NFPA 13 Table 28.2.3.1.1 (C=120, Sch 40)** with automatic:
- C-factor multiplier: `(C / 120)^1.85`
- Internal diameter multiplier: `(d_actual / d_sch40)^4.87`

### 3. Hydraulic Calculation Engine (Dual Solver)
- **Tree Pressure Balancing (Elite Fire / NFPA 13 Method):** Recursive bottom-up pressure propagation with exact 1D bisection scaling of parallel K-factor branches until junction pressures balance within `0.01 psi`.
- **Hardy Cross Loop Solver:** Automatically detects looped/gridded networks via fundamental cycle basis, enforces both KCL (mass continuity) and KVL (zero loop head loss), and iterates sprinkler K-factor discharges.
- **Automatic Most Remote Demand Finder:** Uses Dijkstra hydraulic impedance scoring (friction + elevation + minimum required pressure) to detect the most remote node/cluster and highlight the exact **critical path**.
- **Dual Unit Support:** US Customary IP (`gpm`, `psi`, `ft`, `in`) and SI Metric (`L/min`, `bar`, `m`, `mm`).

### 4. Revit 2026 Integration
- **Ribbon Tab:** `Fire Hydraulics` with 4 commands: *Hydraulic Calculator*, *Highlight Remote Area*, *Reset View Colors*, and *Export Report*.
- **Model Extraction:** Reads `Pipe`, `OST_Sprinklers`, `OST_PipeAccessory`, `OST_PlumbingFixtures`, `OST_MechanicalEquipment`, and `OST_PipeFitting` connected via `ConnectorManager`. Uses Revit 2024+ 64-bit `ElementId.Value`.
- **Critical Path Highlighting:** Applies view-level graphic overrides (Bold Red = Critical Path pipes/fittings, Crimson = Most Remote node, Amber = Active Remote Area).
- **Parameter Writeback:** Writes summary results to `Comments` and (if present in your project/shared parameters) writes:
  - `FF_Flow` (Double/Text)
  - `FF_Pressure` (Double/Text)
  - `FF_Velocity` (Double/Text)
  - `FF_FrictionLoss` (Double/Text)
  - `FF_CriticalPath` (Text: `YES`/`NO`)
  - `FF_MostRemote` (Text: `YES`/`NO`)
  - `FF_HydraulicSummary` (Text)
- **Elite-Style Reports:** Export printable **HTML** (with embedded **N^1.85 Supply vs. Demand SVG chart**) or **CSV**.

---

## Core Hydraulic Formulas

- **Hazen-Williams (IP):** `p_f = 4.52 × Q^1.85 / (C^1.85 × d^4.87)` (psi/ft)
- **Hazen-Williams (SI):** `p_m = 6.05 × 10^5 × Q^1.85 / (C^1.85 × d^4.87)` (bar/m, `Q` in L/min, `d` in mm)
- **Velocity (IP):** `V = 0.4085 × Q / d²` (ft/s) | **Velocity Pressure:** `P_v = 0.001123 × Q² / d⁴` (psi)
- **Elevation Head (IP):** `P_e = 0.433 × Δh` (psi)
- **Sprinkler Discharge:** `Q = K × √P`
- **City Water Supply (N^1.85):** `P_avail(Q) = P_static - (P_static - P_res) × (Q / Q_test)^1.85`

---

## Building & Deploying for Revit 2026 (Windows)

### Prerequisites
- Windows 10/11 (x64)
- Visual Studio 2022 (with **.NET desktop development** workload) and **.NET 8 SDK**
- Autodesk Revit 2026

### Build Option A — Automatic NuGet Revit 2026 API (Recommended)
```powershell
dotnet build src\FireHydraulicCalc.Revit2026\FireHydraulicCalc.Revit2026.csproj -c Release -p:Platform=x64
```

### Build Option B — Local Revit 2026 Installation DLLs
```powershell
dotnet build src\FireHydraulicCalc.Revit2026\FireHydraulicCalc.Revit2026.csproj -c Release -p:Platform=x64 -p:UseLocalRevitApi=true -p:RevitInstallPath="C:\Program Files\Autodesk\Revit 2026"
```

### Automatic Deployment to Revit 2026 Add-ins Folder
Add `-p:DeployToRevitAddins=true` to copy the DLLs and `.addin` manifest directly into `%AppData%\Autodesk\Revit\Addins\2026\`:
```powershell
dotnet build src\FireHydraulicCalc.Revit2026\FireHydraulicCalc.Revit2026.csproj -c Release -p:Platform=x64 -p:DeployToRevitAddins=true
```

Or manually copy:
- `FireHydraulicCalc.Revit2026.addin` → `%AppData%\Autodesk\Revit\Addins\2026\`
- `FireHydraulicCalc.Revit2026.dll` and `FireHydraulicCalc.Core.dll` (and `.pdb`) → `%AppData%\Autodesk\Revit\Addins\2026\FireHydraulicCalc\`

---

## Running Unit Tests (Cross-Platform)

```bash
dotnet test tests/FireHydraulicCalc.Core.Tests/FireHydraulicCalc.Core.Tests.csproj
```
