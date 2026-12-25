using System.Windows;
using System.Windows.Controls;
using BackgroundEraserPro.Core.Export;
using BackgroundEraserPro.Core.Helpers;
using BackgroundEraserPro.Core.Models;
using BackgroundEraserPro.ViewModels;
using Microsoft.Win32;

namespace BackgroundEraserPro.Views;

public partial class ExportDialog : Window
{
    private readonly MainViewModel _vm;

    public ExportDialog(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;

        foreach (ExportImageFormat fmt in Enum.GetValues<ExportImageFormat>())
            FormatCombo.Items.Add(fmt);

        FormatCombo.SelectedItem = _vm.Settings.DefaultExportFormat;
        QualitySlider.Value = _vm.Settings.DefaultJpegQuality;
        MatteHexBox.Text = _vm.Settings.DefaultJpegBackgroundHex;
        StripMetadataCheck.IsChecked = _vm.Settings.StripMetadataByDefault;
        OutputDirBox.Text = _vm.Settings.DefaultOutputDirectory;

        if (_vm.CurrentDocument is not null)
        {
            var stem = Path.GetFileNameWithoutExtension(_vm.CurrentDocument.Metadata.FileName);
            FileNameBox.Text = stem + "_nobg";
            WidthBox.Text = _vm.CurrentDocument.Width.ToString();
            HeightBox.Text = _vm.CurrentDocument.Height.ToString();
        }
        UpdateWarningVisibility();
    }

    private void FormatCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateWarningVisibility();

    private void UpdateWarningVisibility()
    {
        if (FormatCombo.SelectedItem is not ExportImageFormat fmt) return;
        bool supportsAlpha = FormatHelper.SupportsTransparency(fmt);
        JpegWarningBorder.Visibility = !supportsAlpha ? Visibility.Visible : Visibility.Collapsed;
        QualitySlider.IsEnabled = fmt is ExportImageFormat.Jpg or ExportImageFormat.Jpeg or ExportImageFormat.Webp;
        PreviewNote.Text = supportsAlpha
            ? $"Genuine alpha transparency will be preserved in {fmt.ToString().ToUpperInvariant()} (checkerboard is never embedded)."
            : $"Selected {fmt.ToString().ToUpperInvariant()} cannot store transparency. Background matte {MatteHexBox.Text} will be applied explicitly.";
    }

    private void SetMatteWhite_Click(object sender, RoutedEventArgs e) => MatteHexBox.Text = "#FFFFFF";
    private void SetMatteBlack_Click(object sender, RoutedEventArgs e) => MatteHexBox.Text = "#000000";

    private void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Select Export Folder" };
        if (dlg.ShowDialog() == true)
            OutputDirBox.Text = dlg.FolderName;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (FormatCombo.SelectedItem is not ExportImageFormat fmt) return;
        int? tw = int.TryParse(WidthBox.Text, out var w) && w > 0 ? w : null;
        int? th = int.TryParse(HeightBox.Text, out var h) && h > 0 ? h : null;
        RgbColor.TryParseHex(MatteHexBox.Text, out var matte);

        var opts = new ExportOptions
        {
            Format = fmt,
            OutputDirectory = OutputDirBox.Text.Trim(),
            FileNameWithoutExtension = FileNameBox.Text.Trim(),
            Quality = (int)QualitySlider.Value,
            TargetWidth = tw,
            TargetHeight = th,
            MaintainAspectRatio = KeepAspectCheck.IsChecked == true,
            JpegMatteColor = !FormatHelper.SupportsTransparency(fmt) ? matte : null,
            AllowDefaultWhiteMatte = false,
            StripMetadata = StripMetadataCheck.IsChecked == true,
            ConflictResolution = _vm.Settings.DefaultBatchConflictResolution
        };

        var result = await _vm.ExecuteExportAsync(opts);
        if (result is { Success: true })
        {
            MessageBox.Show(
                $"Saved successfully:\n{result.OutputPath}\n\nFormat: {result.Format}\nDimensions: {result.Width} × {result.Height} px\nFile size: {FileSizeHelper.FormatBytes(result.FileSizeBytes)}\nTransparency preserved: {(result.PreservedTransparency ? "Yes" : "No")}",
                "Export Complete",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Close();
        }
    }
}
