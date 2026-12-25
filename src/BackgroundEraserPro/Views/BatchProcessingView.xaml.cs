using System.Windows;
using System.Windows.Controls;
using BackgroundEraserPro.Core.BatchProcessing;
using BackgroundEraserPro.ViewModels;

namespace BackgroundEraserPro.Views;

public partial class BatchProcessingView : UserControl
{
    public BatchProcessingView() => InitializeComponent();

    private void RemoveSelected_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && BatchGrid.SelectedItem is BatchItem item)
            vm.RemoveBatchItem(item);
    }
}
