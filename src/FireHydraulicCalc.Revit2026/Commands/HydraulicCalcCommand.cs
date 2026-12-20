using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using FireHydraulicCalc.Revit2026.UI;

namespace FireHydraulicCalc.Revit2026.Commands;

[Transaction(TransactionMode.Manual)]
public class HydraulicCalcCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        try
        {
            var uiApp = commandData.Application;
            var uiDoc = uiApp.ActiveUIDocument;
            if (uiDoc == null)
            {
                TaskDialog.Show("Fire Hydraulics", "Please open a Revit project document first.");
                return Result.Failed;
            }

            var vm = new MainViewModel(uiDoc);
            var window = new MainWindow(vm);

            // Parent WPF window cleanly to Revit 2026 main window
            new WindowInteropHelper(window).Owner = uiApp.MainWindowHandle;
            window.ShowDialog();

            if (vm.LastResult != null)
                App.LastCalculationResult = vm.LastResult;

            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            message = ex.Message;
            TaskDialog.Show("Fire Hydraulics Error", $"Unexpected error:\n{ex}");
            return Result.Failed;
        }
    }
}
