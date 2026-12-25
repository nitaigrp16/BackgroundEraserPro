using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using BackgroundEraserPro.Core.Models;
using BackgroundEraserPro.ViewModels;
using BackgroundEraserPro.Views;

namespace BackgroundEraserPro;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly Dictionary<NavigationPage, UIElement> _views;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _vm = viewModel;
        DataContext = _vm;

        _views = new Dictionary<NavigationPage, UIElement>
        {
            [NavigationPage.Dashboard] = ViewDashboard,
            [NavigationPage.BackgroundRemover] = ViewBackgroundRemover,
            [NavigationPage.ManualEraser] = ViewManualEraser,
            [NavigationPage.AutomaticAiRemoval] = ViewAutomaticAiRemoval,
            [NavigationPage.BatchProcessing] = ViewBatchProcessing,
            [NavigationPage.BackgroundEditor] = ViewBackgroundEditor,
            [NavigationPage.EdgeRefinement] = ViewEdgeRefinement,
            [NavigationPage.ImageLibrary] = ViewImageLibrary,
            [NavigationPage.RecentProjects] = ViewRecentProjects,
            [NavigationPage.ProcessingHistory] = ViewProcessingHistory,
            [NavigationPage.Settings] = ViewSettings,
            [NavigationPage.HelpAndSupport] = ViewHelpAndSupport,
            [NavigationPage.About] = ViewAbout
        };

        _vm.PropertyChanged += OnVmPropertyChanged;
        ShowPage(_vm.CurrentPage);
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.CurrentPage))
        {
            Dispatcher.Invoke(() => ShowPage(_vm.CurrentPage));
        }
    }

    private readonly List<RadioButton> _navButtons = [];

    private void ShowPage(NavigationPage page)
    {
        foreach (var (key, element) in _views)
        {
            element.Visibility = key == page ? Visibility.Visible : Visibility.Collapsed;
        }
        foreach (var rb in _navButtons)
        {
            rb.IsChecked = rb.Tag is NavigationPage p && p == page;
        }
    }

    private void NavItem_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton rb && !_navButtons.Contains(rb))
        {
            _navButtons.Add(rb);
            rb.IsChecked = rb.Tag is NavigationPage p && p == _vm.CurrentPage;
        }
    }

    private void NavItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton rb && rb.Tag is NavigationPage page)
        {
            _vm.Navigate(page);
        }
    }

    private void NavIcon_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Shapes.Path path && path.Tag is string iconKey && TryFindResource(iconKey) is Geometry geo)
        {
            path.Data = geo;
        }
    }

    private void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_vm.HasDocument) return;
        var dlg = new ExportDialog(_vm) { Owner = this };
        dlg.ShowDialog();
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            await _vm.LoadFilesDroppedAsync(files);
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.Z:
                    _vm.Undo();
                    e.Handled = true;
                    break;
                case Key.Y:
                    _vm.Redo();
                    e.Handled = true;
                    break;
                case Key.O:
                    _ = _vm.ImportImageAsync();
                    e.Handled = true;
                    break;
                case Key.S:
                    _ = _vm.SaveProjectAsync();
                    e.Handled = true;
                    break;
                case Key.E:
                    ExportButton_Click(this, e);
                    e.Handled = true;
                    break;
            }
        }
        else if (e.Key == Key.OemOpenBrackets && _vm.CurrentPage == NavigationPage.ManualEraser)
        {
            _vm.BrushSize = Math.Max(4, _vm.BrushSize - 4);
            e.Handled = true;
        }
        else if (e.Key == Key.OemCloseBrackets && _vm.CurrentPage == NavigationPage.ManualEraser)
        {
            _vm.BrushSize = Math.Min(250, _vm.BrushSize + 4);
            e.Handled = true;
        }
    }
}
