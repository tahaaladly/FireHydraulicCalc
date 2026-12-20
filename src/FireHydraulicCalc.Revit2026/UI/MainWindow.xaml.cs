using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using FireHydraulicCalc.Core.Models;
using FireHydraulicCalc.Core.Utilities;

namespace FireHydraulicCalc.Revit2026.UI;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _viewModel.ResultUpdated += DrawHydraulicCurve;
        Loaded += (_, _) => DrawHydraulicCurve();
    }

    private void HydraulicChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e) =>
        DrawHydraulicCurve();

    /// <summary>
    /// Draws the interactive NFPA 13 N^1.85 hydraulic supply vs. demand curve on the WPF Canvas.
    /// </summary>
    private void DrawHydraulicCurve()
    {
        var canvas = HydraulicChartCanvas;
        if (canvas == null) return;
        canvas.Children.Clear();

        var result = _viewModel.LastResult;
        double w = canvas.ActualWidth;
        double h = canvas.ActualHeight;
        if (result == null || w < 200 || h < 150) return;

        bool isSi = _viewModel.DisplayUnits == UnitSystem.SI;
        string fU = isSi ? "L/min" : "gpm";
        string pU = isSi ? "bar" : "psi";

        const double padL = 62, padR = 26, padT = 26, padB = 46;
        double plotW = w - padL - padR;
        double plotH = h - padT - padB;

        double maxFlowIp = Math.Max(result.TotalSystemDemandFlowGpm * 1.25, result.WaterSupply.TestFlowGpm * 1.2);
        if (maxFlowIp < 100) maxFlowIp = 500;
        double maxQ185 = Math.Pow(maxFlowIp, 1.85);

        double maxPIp = Math.Max(result.FinalRequiredSourcePressurePsi, result.WaterSupply.StaticPressurePsi) * 1.2;
        if (maxPIp < 40) maxPIp = 100;

        double MapX(double qIp) => padL + Math.Pow(Math.Max(0, qIp), 1.85) / maxQ185 * plotW;
        double MapY(double pIp) => padT + plotH - Math.Clamp(pIp, 0, maxPIp) / maxPIp * plotH;

        var gridBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240));
        var axisBrush = new SolidColorBrush(Color.FromRgb(51, 65, 85));
        var textBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105));

        // Horizontal pressure grid lines
        for (int i = 0; i <= 5; i++)
        {
            double pVal = maxPIp * i / 5.0;
            double gy = MapY(pVal);
            AddLine(canvas, padL, gy, w - padR, gy, gridBrush, 1);
            double dispP = isSi ? UnitConverter.PsiToBar(pVal) : pVal;
            AddText(canvas, $"{dispP:0.0}", padL - 44, gy - 8, 10.5, textBrush);
        }

        // Vertical N^1.85 flow ticks
        double[] ticks = [0, 0.25, 0.5, 0.75, 1.0];
        foreach (double tf in ticks)
        {
            double qIp = maxFlowIp * tf;
            double gx = MapX(qIp);
            AddLine(canvas, gx, padT, gx, padT + plotH, gridBrush, 1);
            double dispF = isSi ? UnitConverter.GpmToLpm(qIp) : qIp;
            AddText(canvas, $"{dispF:0}", gx - 16, padT + plotH + 6, 10.5, textBrush);
        }

        // Axes
        AddLine(canvas, padL, padT, padL, padT + plotH, axisBrush, 1.6);
        AddLine(canvas, padL, padT + plotH, w - padR, padT + plotH, axisBrush, 1.6);

        // City Supply Curve (green)
        if (result.WaterSupply.HasCitySupplyTest)
        {
            var supplyPoly = new Polyline
            {
                Stroke = new SolidColorBrush(Color.FromRgb(22, 163, 74)),
                StrokeThickness = 2.6
            };
            for (int i = 0; i <= 40; i++)
            {
                double q = maxFlowIp * i / 40.0;
                supplyPoly.Points.Add(new Point(MapX(q), MapY(result.WaterSupply.GetAvailablePressurePsi(q))));
            }
            canvas.Children.Add(supplyPoly);
        }

        // System Demand Curve (red dashed)
        double elev0 = Math.Max(0, result.RemoteArea.TotalElevationHeadOnCriticalPathPsi);
        double dx0 = MapX(0), dy0 = MapY(elev0);
        double dx1 = MapX(result.TotalSystemDemandFlowGpm), dy1 = MapY(result.FinalRequiredSourcePressurePsi);

        var demandLine = new Line
        {
            X1 = dx0, Y1 = dy0, X2 = dx1, Y2 = dy1,
            Stroke = new SolidColorBrush(Color.FromRgb(220, 38, 38)),
            StrokeThickness = 2.6,
            StrokeDashArray = new DoubleCollection { 6, 3 }
        };
        canvas.Children.Add(demandLine);

        // Demand marker dot
        var dot = new Ellipse
        {
            Width = 10, Height = 10,
            Fill = new SolidColorBrush(Color.FromRgb(220, 38, 38)),
            Stroke = Brushes.White,
            StrokeThickness = 1.5
        };
        Canvas.SetLeft(dot, dx1 - 5);
        Canvas.SetTop(dot, dy1 - 5);
        canvas.Children.Add(dot);

        double lblQ = isSi ? UnitConverter.GpmToLpm(result.TotalSystemDemandFlowGpm) : result.TotalSystemDemandFlowGpm;
        double lblP = isSi ? UnitConverter.PsiToBar(result.FinalRequiredSourcePressurePsi) : result.FinalRequiredSourcePressurePsi;
        AddText(canvas, $"Demand: {lblQ:0.0} {fU} @ {lblP:0.0} {pU}", Math.Max(padL + 6, dx1 - 120), Math.Max(6, dy1 - 22), 11, new SolidColorBrush(Color.FromRgb(153, 27, 27)), bold: true);

        // Axis titles
        AddText(canvas, $"Flow Rate ({fU}) — N^1.85 Scale", padL + plotW / 2 - 75, h - 22, 11, axisBrush, bold: true);
        AddText(canvas, $"Pressure ({pU})", 8, 6, 11, axisBrush, bold: true);

        // Legend box
        AddText(canvas, "— Green: City Supply Curve", w - 210, 10, 10.5, new SolidColorBrush(Color.FromRgb(22, 163, 74)), bold: true);
        AddText(canvas, "-- Red: Required Demand Line", w - 210, 26, 10.5, new SolidColorBrush(Color.FromRgb(220, 38, 38)), bold: true);
    }

    private static void AddLine(Canvas c, double x1, double y1, double x2, double y2, Brush stroke, double thickness)
    {
        c.Children.Add(new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = stroke, StrokeThickness = thickness });
    }

    private static void AddText(Canvas c, string text, double left, double top, double fontSize, Brush fg, bool bold = false)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = fontSize,
            Foreground = fg,
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal
        };
        Canvas.SetLeft(tb, left);
        Canvas.SetTop(tb, top);
        c.Children.Add(tb);
    }
}
