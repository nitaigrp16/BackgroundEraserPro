using System.Windows;
using BackgroundEraserPro.Core.Services;
using BackgroundEraserPro.Helpers;
using BackgroundEraserPro.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BackgroundEraserPro;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(
                $"An unexpected error occurred:\n{args.Exception.Message}\n\nYour original image files have not been modified.",
                "Background Eraser Pro — Recovery",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            args.Handled = true;
        };

        var services = new ServiceCollection();
        services.AddBackgroundEraserCore();
        services.AddSingleton<IDialogService, WpfDialogService>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();

        _serviceProvider = services.BuildServiceProvider();
        var logger = _serviceProvider.GetRequiredService<ILogger<App>>();
        logger.LogInformation("Starting Background Eraser Pro (NitaiStudio.BackgroundEraserPro)...");

        var vm = _serviceProvider.GetRequiredService<MainViewModel>();
        var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        MainWindow = mainWindow;
        mainWindow.Show();

        await vm.InitializeAsync();

        // Support launching directly with an image or .bep project file path
        if (e.Args.Length > 0 && File.Exists(e.Args[0]))
        {
            if (e.Args[0].EndsWith(".bep", StringComparison.OrdinalIgnoreCase))
                await vm.OpenProjectAsync(e.Args[0]);
            else
                await vm.LoadImageFileAsync(e.Args[0]);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _serviceProvider?.GetService<MainViewModel>()?.Dispose();
        _serviceProvider?.Dispose();
        base.OnExit(e);
    }
}
