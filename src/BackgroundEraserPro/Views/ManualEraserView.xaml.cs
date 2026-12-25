using System.Windows;
using System.Windows.Controls;
using BackgroundEraserPro.ViewModels;

namespace BackgroundEraserPro.Views;

public partial class ManualEraserView : UserControl
{
    public ManualEraserView() => InitializeComponent();

    private void Fit_Click(object sender, RoutedEventArgs e) => ManualCanvas.FitToScreen();
    private void Actual_Click(object sender, RoutedEventArgs e) => ManualCanvas.ActualPixels();

    private void ManualCanvas_BrushStrokeCompleted(object? sender, IReadOnlyList<(float X, float Y)> points)
    {
        if (DataContext is MainViewModel vm)
            vm.HandleBrushStroke(points);
    }

    private void ManualCanvas_CanvasPointClicked(object? sender, (int X, int Y) pt)
    {
        if (DataContext is MainViewModel vm)
            vm.HandleCanvasClick(pt.X, pt.Y);
    }

    private async void ManualCanvas_FilesDropped(object? sender, string[] files)
    {
        if (DataContext is MainViewModel vm)
            await vm.LoadFilesDroppedAsync(files);
    }
}
