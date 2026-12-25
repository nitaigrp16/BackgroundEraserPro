using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace BackgroundEraserPro.Views;

public partial class FullScreenPreviewWindow : Window
{
    public FullScreenPreviewWindow(BitmapSource? source)
    {
        InitializeComponent();
        PreviewImage.Source = source;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
    }
}
