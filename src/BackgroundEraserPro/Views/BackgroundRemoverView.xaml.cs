using System.Windows;
using System.Windows.Controls;
using BackgroundEraserPro.ViewModels;

namespace BackgroundEraserPro.Views;

public partial class BackgroundRemoverView : UserControl
{
    public BackgroundRemoverView() => InitializeComponent();

    private void Fit_Click(object sender, RoutedEventArgs e) => MainCanvas.FitToScreen();
    private void Actual_Click(object sender, RoutedEventArgs e) => MainCanvas.ActualPixels();
    private void ZoomIn_Click(object sender, RoutedEventArgs e) => MainCanvas.ZoomIn();
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => MainCanvas.ZoomOut();

    private void FullScreen_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.ComposedPreview is not null)
        {
            new FullScreenPreviewWindow(vm.ComposedPreview) { Owner = Window.GetWindow(this) }.ShowDialog();
        }
    }

    private async void Canvas_FilesDropped(object? sender, string[] files)
    {
        if (DataContext is MainViewModel vm)
            await vm.LoadFilesDroppedAsync(files);
    }
}
