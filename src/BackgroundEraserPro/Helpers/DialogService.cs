using System.Diagnostics;
using System.Windows;
using Microsoft.Win32;

namespace BackgroundEraserPro.Helpers;

public interface IDialogService
{
    string[] PickImportImages(bool multiSelect = true);
    string? PickFolder(string title = "Select Folder");
    string? PickOnnxModelFile();
    string? PickOpenProjectFile();
    string? PickSaveProjectFile(string suggestedName);
    string? PickBackgroundImageFile();
    void ShowError(string title, string message, string? recovery = null);
    void ShowInfo(string title, string message);
    bool Confirm(string title, string message);
    void OpenFolderInExplorer(string path);
    void OpenFileOrUrl(string target);
}

public sealed class WpfDialogService : IDialogService
{
    private const string ImageFilter =
        "Supported Images|*.jpg;*.jpeg;*.png;*.webp;*.bmp;*.tif;*.tiff;*.gif;*.ico|PNG Images|*.png|JPEG Images|*.jpg;*.jpeg|WEBP Images|*.webp|TIFF Images|*.tif;*.tiff|BMP Images|*.bmp|GIF Images|*.gif|ICO Icons|*.ico|All Files|*.*";

    public string[] PickImportImages(bool multiSelect = true)
    {
        var dlg = new OpenFileDialog
        {
            Title = multiSelect ? "Import Images" : "Open Image",
            Filter = ImageFilter,
            Multiselect = multiSelect,
            CheckFileExists = true
        };
        return dlg.ShowDialog() == true ? dlg.FileNames : [];
    }

    public string? PickFolder(string title = "Select Folder")
    {
        var dlg = new OpenFolderDialog
        {
            Title = title,
            Multiselect = false
        };
        return dlg.ShowDialog() == true ? dlg.FolderName : null;
    }

    public string? PickOnnxModelFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Import Local ONNX Segmentation Model",
            Filter = "ONNX Model Files (*.onnx)|*.onnx|All Files (*.*)|*.*",
            CheckFileExists = true
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    public string? PickOpenProjectFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Open Background Eraser Pro Project",
            Filter = "Background Eraser Pro Project (*.bep)|*.bep|All Files (*.*)|*.*",
            CheckFileExists = true
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    public string? PickSaveProjectFile(string suggestedName)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Save Project (.bep)",
            Filter = "Background Eraser Pro Project (*.bep)|*.bep",
            DefaultExt = ".bep",
            FileName = suggestedName,
            AddExtension = true
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    public string? PickBackgroundImageFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Select Background Image",
            Filter = ImageFilter,
            CheckFileExists = true
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    public void ShowError(string title, string message, string? recovery = null)
    {
        var full = string.IsNullOrWhiteSpace(recovery) ? message : $"{message}\n\nSuggestion: {recovery}";
        MessageBox.Show(full, title, MessageBoxButton.OK, MessageBoxImage.Error);
    }

    public void ShowInfo(string title, string message) =>
        MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);

    public bool Confirm(string title, string message) =>
        MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public void OpenFolderInExplorer(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            if (File.Exists(path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            else if (Directory.Exists(path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch { /* ignore shell launch failures */ }
    }

    public void OpenFileOrUrl(string target)
    {
        if (string.IsNullOrWhiteSpace(target)) return;
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch { /* ignore shell launch failures */ }
    }
}
