using BackgroundEraserPro.Core.AI;
using BackgroundEraserPro.Core.BackgroundRemoval;
using BackgroundEraserPro.Core.BatchProcessing;
using BackgroundEraserPro.Core.Data;
using BackgroundEraserPro.Core.Database;
using BackgroundEraserPro.Core.EdgeRefinement;
using BackgroundEraserPro.Core.Export;
using BackgroundEraserPro.Core.ImageProcessing;
using BackgroundEraserPro.Core.Localization;
using BackgroundEraserPro.Core.Logging;
using BackgroundEraserPro.Core.ONNX;
using BackgroundEraserPro.Core.Segmentation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BackgroundEraserPro.Core.Services;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddBackgroundEraserCore(
        this IServiceCollection services,
        string? customDatabasePath = null,
        string? customSettingsPath = null,
        string? customLogDirectory = null)
    {
        services.AddLogging(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Information);
            builder.AddProvider(new RollingFileLoggerProvider(customLogDirectory));
        });

        services.AddSingleton<ISqliteDatabase>(_ => new SqliteDatabase(customDatabasePath));
        services.AddSingleton<IHistoryRepository, HistoryRepository>();
        services.AddSingleton<ILibraryRepository, LibraryRepository>();
        services.AddSingleton<ISettingsService>(_ => new SettingsService(customSettingsPath));
        services.AddSingleton<IProjectService, ProjectService>();

        services.AddSingleton<ILocalizationService, LocalizationService>();
        services.AddSingleton<IHelpContentService, HelpContentService>();
        services.AddSingleton<IDiagnosticsService, DiagnosticsService>();

        services.AddSingleton<IImageLoader, SkiaImageLoader>();
        services.AddSingleton<IImageEditingService, ImageEditingService>();
        services.AddSingleton<IManualRemovalService, ManualRemovalService>();
        services.AddSingleton<IEdgeRefinementService, EdgeRefinementService>();
        services.AddSingleton<IBackgroundReplacementService, BackgroundReplacementService>();

        services.AddSingleton<IOnnxSessionFactory, OnnxSessionFactory>();
        services.AddSingleton<IAiModelManager, AiModelManager>();
        services.AddSingleton<IBackgroundSegmentationService, OnnxBackgroundSegmentationService>();

        services.AddSingleton<IExportService, ExportService>();
        services.AddSingleton<IBatchProcessingService, BatchProcessingService>();

        return services;
    }
}
