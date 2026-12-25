using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media.Imaging;
using BackgroundEraserPro.Core.AI;
using BackgroundEraserPro.Core.BackgroundRemoval;
using BackgroundEraserPro.Core.BatchProcessing;
using BackgroundEraserPro.Core.Data;
using BackgroundEraserPro.Core.Database;
using BackgroundEraserPro.Core.EdgeRefinement;
using BackgroundEraserPro.Core.Export;
using BackgroundEraserPro.Core.Helpers;
using BackgroundEraserPro.Core.ImageProcessing;
using BackgroundEraserPro.Core.Localization;
using BackgroundEraserPro.Core.Models;
using BackgroundEraserPro.Core.Segmentation;
using BackgroundEraserPro.Core.Services;
using BackgroundEraserPro.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace BackgroundEraserPro.ViewModels;

public sealed record NavItem(NavigationPage Page, string TitleKey, string IconKey, string DefaultTitle);

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IImageLoader _imageLoader;
    private readonly IImageEditingService _editingService;
    private readonly IManualRemovalService _manualRemoval;
    private readonly IEdgeRefinementService _edgeRefinement;
    private readonly IBackgroundReplacementService _bgReplacement;
    private readonly IAiModelManager _modelManager;
    private readonly IBackgroundSegmentationService _aiSegmentation;
    private readonly IExportService _exportService;
    private readonly IBatchProcessingService _batchService;
    private readonly ISqliteDatabase _database;
    private readonly IHistoryRepository _historyRepo;
    private readonly ILibraryRepository _libraryRepo;
    private readonly ISettingsService _settingsService;
    private readonly IProjectService _projectService;
    private readonly ILocalizationService _localization;
    private readonly IHelpContentService _helpService;
    private readonly IDiagnosticsService _diagnostics;
    private readonly IDialogService _dialogs;
    private readonly ILogger<MainViewModel> _logger;

    private CancellationTokenSource? _aiCts;
    private CancellationTokenSource? _batchCts;

    public ImageDocument? CurrentDocument { get; private set; }

    public ObservableCollection<NavItem> NavigationItems { get; } = [];
    public ObservableCollection<InstalledModelInfo> InstalledModels { get; } = [];
    public IReadOnlyList<ModelDescriptor> CatalogProfiles => ModelCatalog.BuiltInProfiles;
    public ObservableCollection<BatchItem> BatchQueue { get; } = [];
    public ObservableCollection<HistoryRecord> HistoryItems { get; } = [];
    public ObservableCollection<LibraryItem> LibraryItems { get; } = [];
    public ObservableCollection<RecentProjectEntry> RecentProjects { get; } = [];
    public ObservableCollection<HistoryRecord> RecentExports { get; } = [];
    public ObservableCollection<HelpTopic> FilteredHelpTopics { get; } = [];
    public IReadOnlyList<LanguageOption> SupportedLanguages => _localization.SupportedLanguages;
    public IReadOnlyList<ExportImageFormat> ExportFormats { get; } = Enum.GetValues<ExportImageFormat>();
    public IReadOnlyList<BatchProcessingMode> BatchModes { get; } = Enum.GetValues<BatchProcessingMode>();
    public IReadOnlyList<ConflictResolution> ConflictModes { get; } = Enum.GetValues<ConflictResolution>();
    public IReadOnlyList<AppThemeMode> ThemeModes { get; } = Enum.GetValues<AppThemeMode>();
    public IReadOnlyList<OnnxExecutionProvider> ExecutionProviders { get; } = Enum.GetValues<OnnxExecutionProvider>();
    public IReadOnlyList<BackgroundMode> BackgroundModes { get; } = Enum.GetValues<BackgroundMode>();
    public IReadOnlyList<BackgroundImageFit> BackgroundImageFits { get; } = Enum.GetValues<BackgroundImageFit>();
    public IReadOnlyList<ProductAlignment> ProductAlignments { get; } = Enum.GetValues<ProductAlignment>();

    // Navigation & Shell
    [ObservableProperty] private NavigationPage _currentPage = NavigationPage.Dashboard;
    [ObservableProperty] private string _currentPageTitle = "Dashboard";
    [ObservableProperty] private string _statusMessage = "Ready — 100% Offline & Private";
    [ObservableProperty] private string? _errorBannerMessage;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private int _busyProgress;
    [ObservableProperty] private string _busyStage = string.Empty;

    // Image & Preview state
    [ObservableProperty] private bool _hasDocument;
    [ObservableProperty] private BitmapSource? _originalPreview;
    [ObservableProperty] private BitmapSource? _processedPreview;
    [ObservableProperty] private BitmapSource? _composedPreview;
    [ObservableProperty] private string _documentTitle = "No image loaded";
    [ObservableProperty] private string _documentInfoText = "Import an image or drag & drop onto the canvas";
    [ObservableProperty] private string _documentFormatText = "—";
    [ObservableProperty] private string _originalSizeText = "—";
    [ObservableProperty] private string _maskCoverageText = "—";
    [ObservableProperty] private string _exifOrientationText = "—";
    [ObservableProperty] private bool _canUndo;
    [ObservableProperty] private bool _canRedo;
    [ObservableProperty] private string _undoLabel = "Undo";
    [ObservableProperty] private string _redoLabel = "Redo";
    [ObservableProperty] private bool _showBeforeAfterSlider;
    [ObservableProperty] private bool _showSideBySide;
    [ObservableProperty] private bool _showCheckerboard = true;
    [ObservableProperty] private double _zoomLevel = 1.0;

    // Manual Removal State
    [ObservableProperty] private ManualToolType _activeTool = ManualToolType.EraserBrush;
    [ObservableProperty] private double _brushSize = 36;
    [ObservableProperty] private double _brushHardness = 0.7;
    [ObservableProperty] private double _brushOpacity = 1.0;
    [ObservableProperty] private double _brushFeather = 0.2;
    [ObservableProperty] private double _magicTolerance = 22;
    [ObservableProperty] private bool _magicContiguous = true;
    [ObservableProperty] private double _magicFeather = 1.0;
    [ObservableProperty] private bool _magicSmoothEdges = true;
    [ObservableProperty] private string _selectedColorHex = "#FFFFFF";
    [ObservableProperty] private double _colorSelectionTolerance = 24;
    [ObservableProperty] private bool _hasActiveSelection;

    // Automatic AI State
    [ObservableProperty] private InstalledModelInfo? _selectedInstalledModel;
    [ObservableProperty] private bool _hasValidAiModel;
    [ObservableProperty] private string _aiStatusText = "No local ONNX model detected. Manual removal works without a model.";
    [ObservableProperty] private bool _aiRefineEdges = true;
    [ObservableProperty] private int _aiProgressPercent;
    [ObservableProperty] private string _aiProgressStage = string.Empty;
    [ObservableProperty] private bool _isAiRunning;
    [ObservableProperty] private string _lastInferenceSummary = "Not run yet";

    // Edge Refinement State
    [ObservableProperty] private double _edgeSmoothRadius;
    [ObservableProperty] private double _edgeFeatherRadius;
    [ObservableProperty] private int _edgeExpandContract;
    [ObservableProperty] private double _edgeDecontaminate;
    [ObservableProperty] private double _edgeFringeRemoval;
    [ObservableProperty] private double _edgeMaskBlur;
    [ObservableProperty] private double _edgeMaskContrast;
    [ObservableProperty] private double _edgeMaskThreshold;
    [ObservableProperty] private bool _edgeHairRefinement;

    // Image Editing & Adjustments State
    [ObservableProperty] private double _adjBrightness;
    [ObservableProperty] private double _adjContrast;
    [ObservableProperty] private double _adjSaturation;
    [ObservableProperty] private double _adjExposure;
    [ObservableProperty] private int _resizeWidth = 800;
    [ObservableProperty] private int _resizeHeight = 600;
    [ObservableProperty] private int _cropX;
    [ObservableProperty] private int _cropY;
    [ObservableProperty] private int _cropWidth = 400;
    [ObservableProperty] private int _cropHeight = 400;

    // Background Replacement & Product Photo Mode
    [ObservableProperty] private BackgroundMode _bgMode = BackgroundMode.Transparent;
    [ObservableProperty] private string _bgPrimaryHex = "#FFFFFF";
    [ObservableProperty] private string _bgSecondaryHex = "#0D7CFF";
    [ObservableProperty] private byte _bgColorR = 255;
    [ObservableProperty] private byte _bgColorG = 255;
    [ObservableProperty] private byte _bgColorB = 255;
    [ObservableProperty] private double _bgGradientAngle = 135;
    [ObservableProperty] private string _bgImagePath = string.Empty;
    [ObservableProperty] private BackgroundImageFit _bgImageFit = BackgroundImageFit.Fill;
    [ObservableProperty] private double _bgBlurRadius;
    [ObservableProperty] private double _fgScale = 1.0;
    [ObservableProperty] private double _fgOffsetX;
    [ObservableProperty] private double _fgOffsetY;
    [ObservableProperty] private bool _productModeEnabled;
    [ObservableProperty] private int _productPadding = 32;
    [ObservableProperty] private bool _productShadowEnabled = true;
    [ObservableProperty] private double _productShadowIntensity = 0.35;
    [ObservableProperty] private double _productShadowBlur = 18;
    [ObservableProperty] private ProductAlignment _productAlignment = ProductAlignment.Center;
    [ObservableProperty] private int _productCanvasWidth = 1080;
    [ObservableProperty] private int _productCanvasHeight = 1080;

    // Batch State
    [ObservableProperty] private BatchProcessingMode _batchMode = BatchProcessingMode.CornerColorAutoRemove;
    [ObservableProperty] private ExportImageFormat _batchOutputFormat = ExportImageFormat.Png;
    [ObservableProperty] private string _batchOutputDirectory = string.Empty;
    [ObservableProperty] private string _batchSuffix = "_nobg";
    [ObservableProperty] private int _batchQuality = 92;
    [ObservableProperty] private string _batchBackgroundHex = "#FFFFFF";
    [ObservableProperty] private ConflictResolution _batchConflictMode = ConflictResolution.AutoRename;
    [ObservableProperty] private int _batchConcurrency = 2;
    [ObservableProperty] private double _batchTolerance = 22;
    [ObservableProperty] private bool _isBatchRunning;
    [ObservableProperty] private bool _isBatchPaused;
    [ObservableProperty] private int _batchTotal;
    [ObservableProperty] private int _batchCompleted;
    [ObservableProperty] private int _batchProcessingCount;
    [ObservableProperty] private int _batchFailed;
    [ObservableProperty] private int _batchRemaining;
    [ObservableProperty] private double _batchOverallPercent;
    [ObservableProperty] private string _batchCurrentFile = "—";

    // Dashboard & Data Filters
    [ObservableProperty] private DashboardStats _dashboardStats = new();
    [ObservableProperty] private string _historySearch = string.Empty;
    [ObservableProperty] private HistoryRecord? _selectedHistoryItem;
    [ObservableProperty] private string _librarySearch = string.Empty;
    [ObservableProperty] private string _libraryFormatFilter = "All";
    [ObservableProperty] private LibraryItem? _selectedLibraryItem;
    [ObservableProperty] private RecentProjectEntry? _selectedRecentProject;
    [ObservableProperty] private string _helpSearch = string.Empty;
    [ObservableProperty] private HelpTopic? _selectedHelpTopic;

    // Settings & Diagnostics
    [ObservableProperty] private AppSettings _settings = new();
    [ObservableProperty] private SystemDiagnosticsInfo? _systemDiagnostics;
    [ObservableProperty] private string _privacySummary = string.Empty;

    public string CurrentProjectPath { get; private set; } = string.Empty;
    public string OfflineBadgeText => _localization["Status.OfflineReady"];
    public string AppBrandingText => _localization["App.Branding"];
    public string AppTaglineText => _localization["App.Tagline"];

    public MainViewModel(
        IImageLoader imageLoader,
        IImageEditingService editingService,
        IManualRemovalService manualRemoval,
        IEdgeRefinementService edgeRefinement,
        IBackgroundReplacementService bgReplacement,
        IAiModelManager modelManager,
        IBackgroundSegmentationService aiSegmentation,
        IExportService exportService,
        IBatchProcessingService batchService,
        ISqliteDatabase database,
        IHistoryRepository historyRepo,
        ILibraryRepository libraryRepo,
        ISettingsService settingsService,
        IProjectService projectService,
        ILocalizationService localization,
        IHelpContentService helpService,
        IDiagnosticsService diagnostics,
        IDialogService dialogs,
        ILogger<MainViewModel> logger)
    {
        _imageLoader = imageLoader;
        _editingService = editingService;
        _manualRemoval = manualRemoval;
        _edgeRefinement = edgeRefinement;
        _bgReplacement = bgReplacement;
        _modelManager = modelManager;
        _aiSegmentation = aiSegmentation;
        _exportService = exportService;
        _batchService = batchService;
        _database = database;
        _historyRepo = historyRepo;
        _libraryRepo = libraryRepo;
        _settingsService = settingsService;
        _projectService = projectService;
        _localization = localization;
        _helpService = helpService;
        _diagnostics = diagnostics;
        _dialogs = dialogs;
        _logger = logger;

        BuildNavigationItems();
        RefreshHelpTopics();
        SelectedHelpTopic = FilteredHelpTopics.FirstOrDefault();
    }

    private void BuildNavigationItems()
    {
        NavigationItems.Clear();
        NavigationItems.Add(new(NavigationPage.Dashboard, "Nav.Dashboard", "IconDashboard", "Dashboard"));
        NavigationItems.Add(new(NavigationPage.BackgroundRemover, "Nav.BackgroundRemover", "IconRemover", "Background Remover"));
        NavigationItems.Add(new(NavigationPage.ManualEraser, "Nav.ManualEraser", "IconEraser", "Manual Eraser"));
        NavigationItems.Add(new(NavigationPage.AutomaticAiRemoval, "Nav.AutomaticAiRemoval", "IconSparkle", "Automatic AI Removal"));
        NavigationItems.Add(new(NavigationPage.BatchProcessing, "Nav.BatchProcessing", "IconBatch", "Batch Processing"));
        NavigationItems.Add(new(NavigationPage.BackgroundEditor, "Nav.BackgroundEditor", "IconLayers", "Background Editor"));
        NavigationItems.Add(new(NavigationPage.EdgeRefinement, "Nav.EdgeRefinement", "IconEdge", "Edge Refinement"));
        NavigationItems.Add(new(NavigationPage.ImageLibrary, "Nav.ImageLibrary", "IconLibrary", "Image Library"));
        NavigationItems.Add(new(NavigationPage.RecentProjects, "Nav.RecentProjects", "IconFolder", "Recent Projects"));
        NavigationItems.Add(new(NavigationPage.ProcessingHistory, "Nav.ProcessingHistory", "IconHistory", "Processing History"));
        NavigationItems.Add(new(NavigationPage.Settings, "Nav.Settings", "IconSettings", "Settings"));
        NavigationItems.Add(new(NavigationPage.HelpAndSupport, "Nav.HelpAndSupport", "IconHelp", "Help & Support"));
        NavigationItems.Add(new(NavigationPage.About, "Nav.About", "IconInfo", "About"));
    }

    public async Task InitializeAsync()
    {
        try
        {
            await _database.InitializeAsync();
            Settings = await _settingsService.LoadAsync();
            _localization.SetLanguage(Settings.Language);
            ThemeManager.ApplyTheme(Settings.Theme);
            BatchOutputDirectory = Settings.DefaultOutputDirectory;
            BatchOutputFormat = Settings.DefaultExportFormat;
            BatchQuality = Settings.DefaultJpegQuality;
            BatchConcurrency = Settings.MaxBatchConcurrency;
            BatchConflictMode = Settings.DefaultBatchConflictResolution;

            SystemDiagnostics = _diagnostics.GetSystemInfo();
            PrivacySummary = _diagnostics.GetPrivacySummary();

            RefreshInstalledModels();
            await RefreshDashboardAsync();
            await RefreshHistoryAsync();
            await RefreshLibraryAsync();
            await RefreshRecentProjectsAsync();
            OnPropertyChanged(nameof(OfflineBadgeText));
            OnPropertyChanged(nameof(AppBrandingText));
            OnPropertyChanged(nameof(AppTaglineText));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Startup initialization warning.");
            SetError($"Initialization warning: {ex.Message}");
        }
    }

    [RelayCommand]
    public void Navigate(NavigationPage page)
    {
        CurrentPage = page;
        var nav = NavigationItems.FirstOrDefault(n => n.Page == page);
        CurrentPageTitle = nav is not null ? _localization.GetString(nav.TitleKey, nav.DefaultTitle) : page.ToString();
        if (page == NavigationPage.Dashboard) _ = RefreshDashboardAsync();
        if (page == NavigationPage.ProcessingHistory) _ = RefreshHistoryAsync();
        if (page == NavigationPage.ImageLibrary) _ = RefreshLibraryAsync();
        if (page == NavigationPage.RecentProjects) _ = RefreshRecentProjectsAsync();
    }

    [RelayCommand]
    public void ToggleThemeQuick()
    {
        Settings.Theme = Settings.Theme == AppThemeMode.Dark ? AppThemeMode.Light : AppThemeMode.Dark;
        ThemeManager.ApplyTheme(Settings.Theme);
        _ = _settingsService.SaveAsync(Settings);
        StatusMessage = $"Switched to {Settings.Theme} theme.";
    }

    [RelayCommand]
    public void DismissError() => ErrorBannerMessage = null;

    // ─── Import & Document Lifecycle ───────────────────────────────────────

    [RelayCommand]
    public async Task ImportImageAsync()
    {
        var files = _dialogs.PickImportImages(multiSelect: false);
        if (files.Length == 0) return;
        await LoadImageFileAsync(files[0]);
    }

    public async Task LoadFilesDroppedAsync(string[] files)
    {
        var supported = files.Where(FormatHelper.IsSupportedImportPath).ToArray();
        if (supported.Length == 0)
        {
            SetError("No supported image files found. Supported: JPG, JPEG, PNG, WEBP, BMP, TIFF, GIF, ICO.");
            return;
        }
        if (CurrentPage == NavigationPage.BatchProcessing || supported.Length > 1)
        {
            foreach (var f in supported)
            {
                if (!BatchQueue.Any(b => string.Equals(b.SourcePath, f, StringComparison.OrdinalIgnoreCase)))
                    BatchQueue.Add(new BatchItem { SourcePath = f });
            }
            BatchTotal = BatchQueue.Count;
            BatchRemaining = BatchQueue.Count(b => b.Status == ProcessingStatus.Pending);
            Navigate(NavigationPage.BatchProcessing);
            StatusMessage = $"Added {supported.Length} image(s) to batch queue.";
        }
        else
        {
            await LoadImageFileAsync(supported[0]);
        }
    }

    public async Task LoadImageFileAsync(string path)
    {
        IsBusy = true;
        BusyStage = $"Opening {Path.GetFileName(path)}...";
        ErrorBannerMessage = null;
        try
        {
            int maxDim = Settings.LowMemoryMode ? Math.Min(Settings.MaxWorkingImageDimension, 4096) : Settings.MaxWorkingImageDimension;
            var doc = await _imageLoader.LoadAsync(path, maxDim);
            CurrentDocument?.Dispose();
            CurrentDocument = doc;
            CurrentDocument.History.UpdateLimits(Settings.UndoMaxSteps, Settings.UndoHistoryLimitMegabytes * 1024L * 1024L);
            CurrentDocument.History.Changed += (_, _) => Application.Current?.Dispatcher.Invoke(SyncHistoryState);
            CurrentProjectPath = string.Empty;

            HasDocument = true;
            DocumentTitle = doc.Metadata.FileName;
            DocumentFormatText = doc.Metadata.FormatName;
            OriginalSizeText = FileSizeHelper.FormatBytes(doc.Metadata.OriginalFileSizeBytes);
            ExifOrientationText = doc.Metadata.ExifOrientation;
            DocumentInfoText = $"{doc.Width} × {doc.Height} px · {doc.Metadata.FormatName} · {OriginalSizeText}" +
                               (doc.Metadata.WasDownscaledForMemory ? " (scaled for memory safety)" : "");
            ResizeWidth = doc.Width;
            ResizeHeight = doc.Height;
            CropX = 0;
            CropY = 0;
            CropWidth = doc.Width;
            CropHeight = doc.Height;
            ResetSlidersToDoc();

            OriginalPreview = SkiaWpfBridge.ToBitmapSource(doc.SourceBitmap);
            RefreshPreviews();
            SyncHistoryState();

            // Record in SQLite Image Library (metadata only, no image bytes)
            await _libraryRepo.UpsertAsync(new LibraryItem
            {
                FilePath = path,
                FileName = doc.Metadata.FileName,
                Format = doc.Metadata.FormatName,
                Width = doc.Metadata.OriginalWidth,
                Height = doc.Metadata.OriginalHeight,
                FileSizeBytes = doc.Metadata.OriginalFileSizeBytes,
                HasAlpha = doc.Metadata.OriginalHasAlpha,
                LastOpenedAt = DateTimeOffset.UtcNow
            });

            if (CurrentPage == NavigationPage.Dashboard)
                Navigate(NavigationPage.BackgroundRemover);
            StatusMessage = $"Loaded {doc.Metadata.FileName} ({doc.Width}×{doc.Height}).";
        }
        catch (AppErrorException ex)
        {
            SetError($"{ex.Message} — {ex.RecoverySuggestion}");
            _dialogs.ShowError("Import Failed", ex.Message, ex.RecoverySuggestion);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error loading {Path}", path);
            SetError($"Failed to open image: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
            BusyStage = string.Empty;
        }
    }

    public void RefreshPreviews()
    {
        if (CurrentDocument is null)
        {
            ProcessedPreview = null;
            ComposedPreview = null;
            MaskCoverageText = "—";
            return;
        }

        using var fg = HasLiveEdgePreview()
            ? _edgeRefinement.RenderRefinedForeground(CurrentDocument, BuildEdgeState())
            : CurrentDocument.RenderForegroundBitmap(applyAdjustments: true);

        ProcessedPreview = SkiaWpfBridge.ToBitmapSource(fg);

        var bgState = BuildBackgroundState();
        if (bgState.Mode == BackgroundMode.Transparent && !bgState.ProductModeEnabled && !bgState.SoftShadowEnabled)
        {
            ComposedPreview = ProcessedPreview;
        }
        else
        {
            using var comp = _bgReplacement.ComposeForeground(fg, bgState, TryLoadBgImage());
            ComposedPreview = SkiaWpfBridge.ToBitmapSource(comp);
        }

        MaskCoverageText = $"{CurrentDocument.Mask.ComputeForegroundRatio() * 100:0.1}% foreground";
        HasActiveSelection = CurrentDocument.SelectionMask is not null;
    }

    private void SyncHistoryState()
    {
        if (CurrentDocument is null)
        {
            CanUndo = false;
            CanRedo = false;
            UndoLabel = "Undo";
            RedoLabel = "Redo";
            return;
        }
        CanUndo = CurrentDocument.History.CanUndo;
        CanRedo = CurrentDocument.History.CanRedo;
        UndoLabel = CanUndo ? $"Undo ({CurrentDocument.History.UndoCount})" : "Undo";
        RedoLabel = CanRedo ? $"Redo ({CurrentDocument.History.RedoCount})" : "Redo";
    }

    [RelayCommand]
    public void Undo()
    {
        if (CurrentDocument?.History.Undo() == true)
        {
            OriginalPreview = SkiaWpfBridge.ToBitmapSource(CurrentDocument.SourceBitmap);
            SyncDocumentDimensionLabels();
            RefreshPreviews();
            StatusMessage = "Undid last edit.";
        }
    }

    [RelayCommand]
    public void Redo()
    {
        if (CurrentDocument?.History.Redo() == true)
        {
            OriginalPreview = SkiaWpfBridge.ToBitmapSource(CurrentDocument.SourceBitmap);
            SyncDocumentDimensionLabels();
            RefreshPreviews();
            StatusMessage = "Redid edit.";
        }
    }

    private void SyncDocumentDimensionLabels()
    {
        if (CurrentDocument is null) return;
        DocumentInfoText = $"{CurrentDocument.Width} × {CurrentDocument.Height} px · {CurrentDocument.Metadata.FormatName} · {OriginalSizeText}";
        ResizeWidth = CurrentDocument.Width;
        ResizeHeight = CurrentDocument.Height;
    }

    // ─── Manual Removal Commands ───────────────────────────────────────────

    [RelayCommand] public void SelectTool(ManualToolType tool) => ActiveTool = tool;

    public void HandleBrushStroke(IReadOnlyList<(float X, float Y)> points)
    {
        if (CurrentDocument is null) return;
        var brush = new BrushSettings((float)BrushSize, (float)BrushHardness, (float)BrushOpacity, (float)BrushFeather);
        bool restore = ActiveTool == ManualToolType.RestoreBrush;
        _manualRemoval.ApplyBrushStroke(CurrentDocument, points, brush, restore);
        RefreshPreviews();
        StatusMessage = restore ? "Applied restore brush stroke." : "Applied eraser brush stroke.";
    }

    public void HandleCanvasClick(int x, int y)
    {
        if (CurrentDocument is null) return;
        if (ActiveTool == ManualToolType.MagicEraser)
        {
            var opts = new MagicEraserOptions((float)MagicTolerance, MagicContiguous, (float)MagicFeather, MagicSmoothEdges);
            _manualRemoval.ApplyMagicEraser(CurrentDocument, x, y, opts);
            RefreshPreviews();
            StatusMessage = $"Magic eraser applied at ({x}, {y}).";
        }
        else if (ActiveTool == ManualToolType.ColorPicker)
        {
            var sampled = _manualRemoval.SampleColor(CurrentDocument, x, y);
            SelectedColorHex = sampled.ToHex();
            StatusMessage = $"Sampled background color {SelectedColorHex} at ({x}, {y}).";
        }
    }

    [RelayCommand]
    public void PreviewColorSelection()
    {
        if (CurrentDocument is null) return;
        if (!RgbColor.TryParseHex(SelectedColorHex, out var color)) color = RgbColor.White;
        _manualRemoval.SelectColorRange(CurrentDocument, new ColorSelectionOptions(color, (float)ColorSelectionTolerance, (float)MagicFeather));
        HasActiveSelection = true;
        StatusMessage = $"Selected color range around {SelectedColorHex} (tolerance {ColorSelectionTolerance:0}).";
    }

    [RelayCommand]
    public void RemoveSelectedBackground()
    {
        if (CurrentDocument is null) return;
        if (CurrentDocument.SelectionMask is null)
            PreviewColorSelection();
        _manualRemoval.RemoveSelectedBackground(CurrentDocument);
        RefreshPreviews();
        StatusMessage = "Removed selected background color region.";
    }

    [RelayCommand]
    public void InvertSelection()
    {
        if (CurrentDocument is null) return;
        _manualRemoval.InvertSelection(CurrentDocument);
        HasActiveSelection = true;
        StatusMessage = "Inverted selection mask.";
    }

    [RelayCommand]
    public void ClearSelection()
    {
        if (CurrentDocument is null) return;
        _manualRemoval.ClearSelection(CurrentDocument);
        HasActiveSelection = false;
        StatusMessage = "Cleared active selection.";
    }

    [RelayCommand]
    public void InvertMask()
    {
        if (CurrentDocument is null) return;
        _manualRemoval.InvertMask(CurrentDocument);
        RefreshPreviews();
        StatusMessage = "Inverted foreground mask.";
    }

    [RelayCommand]
    public void ApplyMaskPermanently()
    {
        if (CurrentDocument is null) return;
        _manualRemoval.ApplyMaskPermanently(CurrentDocument);
        OriginalPreview = SkiaWpfBridge.ToBitmapSource(CurrentDocument.SourceBitmap);
        RefreshPreviews();
        StatusMessage = "Applied alpha mask permanently (undoable).";
    }

    [RelayCommand]
    public void ResetMask()
    {
        if (CurrentDocument is null) return;
        _manualRemoval.ResetMask(CurrentDocument);
        RefreshPreviews();
        StatusMessage = "Reset mask to original image alpha.";
    }

    // ─── Automatic Offline AI Commands ─────────────────────────────────────

    [RelayCommand]
    public void RefreshInstalledModels()
    {
        InstalledModels.Clear();
        var models = _modelManager.DiscoverInstalledModels(Settings.AiModelsDirectory);
        foreach (var m in models) InstalledModels.Add(m);

        SelectedInstalledModel = InstalledModels.FirstOrDefault(m => m.IsValid && m.Descriptor.Id == Settings.SelectedAiModelId)
                                 ?? InstalledModels.FirstOrDefault(m => m.IsValid);
        HasValidAiModel = SelectedInstalledModel is not null;
        AiStatusText = HasValidAiModel
            ? $"Ready offline: {SelectedInstalledModel!.Descriptor.DisplayName} ({SelectedInstalledModel.Descriptor.LicenseName})"
            : "No local ONNX model installed. Manual Eraser & Magic Eraser work immediately offline without a model.";
    }

    [RelayCommand]
    public async Task ImportOnnxModelAsync()
    {
        var file = _dialogs.PickOnnxModelFile();
        if (file is null) return;
        IsBusy = true;
        BusyStage = "Validating ONNX model...";
        try
        {
            var imported = await _modelManager.ImportModelFileAsync(file, Settings.AiModelsDirectory);
            RefreshInstalledModels();
            SelectedInstalledModel = InstalledModels.FirstOrDefault(m => string.Equals(m.FilePath, imported.FilePath, StringComparison.OrdinalIgnoreCase));
            Settings.SelectedAiModelId = imported.Descriptor.Id;
            await _settingsService.SaveAsync(Settings);
            StatusMessage = $"Imported & validated {imported.Descriptor.DisplayName}.";
            _dialogs.ShowInfo("Model Ready", $"Successfully validated and installed:\n{imported.Descriptor.DisplayName}\nLicense: {imported.Descriptor.LicenseName}\nInput: [{string.Join(", ", imported.InputShape)}]\nSHA-256: {imported.Sha256Hash[..16]}...");
        }
        catch (AppErrorException ex)
        {
            SetError($"{ex.Message} — {ex.RecoverySuggestion}");
            _dialogs.ShowError("Model Import Failed", ex.Message, ex.RecoverySuggestion);
        }
        finally
        {
            IsBusy = false;
            BusyStage = string.Empty;
        }
    }

    [RelayCommand]
    public void OpenModelsFolder()
    {
        var dir = _modelManager.GetModelsDirectory(Settings.AiModelsDirectory);
        Directory.CreateDirectory(dir);
        _dialogs.OpenFolderInExplorer(dir);
    }

    [RelayCommand]
    public async Task RunAutomaticAiRemovalAsync()
    {
        if (CurrentDocument is null)
        {
            _dialogs.ShowInfo("No Image", "Import an image first before running Automatic AI Removal.");
            return;
        }
        if (SelectedInstalledModel is null || !SelectedInstalledModel.IsValid)
        {
            Navigate(NavigationPage.AutomaticAiRemoval);
            _dialogs.ShowInfo("AI Model Required", "No local ONNX segmentation model is installed yet.\n\nImport a commercially compatible .onnx model (e.g., u2netp.onnx, Apache-2.0) under Model Setup, or use Manual Eraser without an AI model.");
            return;
        }

        _aiCts?.Cancel();
        _aiCts = new CancellationTokenSource();
        IsAiRunning = true;
        AiProgressPercent = 0;
        AiProgressStage = "Starting local inference...";
        ErrorBannerMessage = null;
        try
        {
            var progress = new Progress<SegmentationProgress>(p =>
            {
                AiProgressPercent = p.Percent;
                AiProgressStage = p.Stage;
            });
            var result = await _aiSegmentation.RemoveBackgroundAsync(
                CurrentDocument,
                SelectedInstalledModel.FilePath,
                SelectedInstalledModel.Descriptor,
                Settings.PreferredExecutionProvider,
                Settings.CpuThreadLimit,
                AiRefineEdges,
                progress,
                _aiCts.Token);

            RefreshPreviews();
            LastInferenceSummary = $"{result.ModelName} · {result.ExecutionProviderUsed} · {result.Elapsed.TotalSeconds:0.00}s · {result.ForegroundCoverageRatio * 100:0.1}% foreground";
            StatusMessage = $"AI background removed in {result.Elapsed.TotalSeconds:0.00}s ({result.ExecutionProviderUsed}).";

            await _historyRepo.AddAsync(new HistoryRecord
            {
                SourceFileName = CurrentDocument.Metadata.FileName,
                SourcePath = CurrentDocument.Metadata.FilePath,
                OutputFileName = "(In Editor)",
                OutputPath = string.Empty,
                Method = ProcessingMethod.AutomaticAi,
                OutputFormat = CurrentDocument.Metadata.FormatName,
                Width = CurrentDocument.Width,
                Height = CurrentDocument.Height,
                Status = ProcessingStatus.Completed
            });
        }
        catch (AppErrorException ex)
        {
            SetError($"{ex.Message} — {ex.RecoverySuggestion}");
            AiProgressStage = ex.Message;
        }
        finally
        {
            IsAiRunning = false;
        }
    }

    [RelayCommand]
    public void CancelAiRemoval()
    {
        _aiCts?.Cancel();
        AiProgressStage = "Cancelling...";
    }

    // ─── Edge Refinement & Image Editing ───────────────────────────────────

    private bool HasLiveEdgePreview() =>
        EdgeSmoothRadius > 0.1 || EdgeFeatherRadius > 0.1 || EdgeExpandContract != 0 ||
        EdgeDecontaminate > 0.01 || EdgeFringeRemoval > 0.01 || EdgeMaskBlur > 0.1 ||
        Math.Abs(EdgeMaskContrast) > 0.01 || EdgeMaskThreshold > 0.01 || EdgeHairRefinement;

    private ProjectEdgeState BuildEdgeState() => new()
    {
        SmoothRadius = (float)EdgeSmoothRadius,
        FeatherRadius = (float)EdgeFeatherRadius,
        ExpandContractPixels = EdgeExpandContract,
        DecontaminateStrength = (float)EdgeDecontaminate,
        FringeRemovalStrength = (float)EdgeFringeRemoval,
        MaskBlurRadius = (float)EdgeMaskBlur,
        MaskContrast = (float)EdgeMaskContrast,
        MaskThreshold = (float)EdgeMaskThreshold,
        HairRefinementEnabled = EdgeHairRefinement
    };

    [RelayCommand]
    public void ApplyEdgeRefinement()
    {
        if (CurrentDocument is null) return;
        _edgeRefinement.ApplyRefinementToDocument(CurrentDocument, BuildEdgeState());
        RefreshPreviews();
        StatusMessage = "Applied edge refinement to foreground mask.";
    }

    [RelayCommand]
    public void ResetEdgeRefinement()
    {
        EdgeSmoothRadius = 0;
        EdgeFeatherRadius = 0;
        EdgeExpandContract = 0;
        EdgeDecontaminate = 0;
        EdgeFringeRemoval = 0;
        EdgeMaskBlur = 0;
        EdgeMaskContrast = 0;
        EdgeMaskThreshold = 0;
        EdgeHairRefinement = false;
        RefreshPreviews();
    }

    [RelayCommand] public void Rotate90Cw() { if (CurrentDocument is null) return; _editingService.Rotate90Clockwise(CurrentDocument); AfterGeometryChange("Rotated 90° clockwise."); }
    [RelayCommand] public void Rotate180() { if (CurrentDocument is null) return; _editingService.Rotate180(CurrentDocument); AfterGeometryChange("Rotated 180°."); }
    [RelayCommand] public void FlipHorizontal() { if (CurrentDocument is null) return; _editingService.FlipHorizontal(CurrentDocument); AfterGeometryChange("Flipped horizontally."); }
    [RelayCommand] public void FlipVertical() { if (CurrentDocument is null) return; _editingService.FlipVertical(CurrentDocument); AfterGeometryChange("Flipped vertically."); }

    [RelayCommand]
    public void ApplyCrop()
    {
        if (CurrentDocument is null) return;
        _editingService.Crop(CurrentDocument, new CropRect(CropX, CropY, Math.Max(1, CropWidth), Math.Max(1, CropHeight)));
        AfterGeometryChange($"Cropped to {CurrentDocument.Width}×{CurrentDocument.Height}.");
    }

    [RelayCommand]
    public void ApplyResize()
    {
        if (CurrentDocument is null) return;
        _editingService.Resize(CurrentDocument, Math.Max(1, ResizeWidth), Math.Max(1, ResizeHeight));
        AfterGeometryChange($"Resized to {CurrentDocument.Width}×{CurrentDocument.Height}.");
    }

    [RelayCommand]
    public void ApplyColorAdjustments()
    {
        if (CurrentDocument is null) return;
        _editingService.SetAdjustments(CurrentDocument, new ProjectAdjustmentState
        {
            Brightness = (float)AdjBrightness,
            Contrast = (float)AdjContrast,
            Saturation = (float)AdjSaturation,
            Exposure = (float)AdjExposure
        });
        RefreshPreviews();
        StatusMessage = "Updated color adjustments.";
    }

    [RelayCommand]
    public void ResetColorAdjustments()
    {
        AdjBrightness = AdjContrast = AdjSaturation = AdjExposure = 0;
        ApplyColorAdjustments();
    }

    private void AfterGeometryChange(string msg)
    {
        if (CurrentDocument is null) return;
        OriginalPreview = SkiaWpfBridge.ToBitmapSource(CurrentDocument.SourceBitmap);
        SyncDocumentDimensionLabels();
        RefreshPreviews();
        StatusMessage = msg;
    }

    // ─── Background Replacement & Product Photo Mode ───────────────────────

    private ProjectBackgroundState BuildBackgroundState() => new()
    {
        Mode = BgMode,
        PrimaryColorHex = BgPrimaryHex,
        SecondaryColorHex = BgSecondaryHex,
        GradientAngleDegrees = (float)BgGradientAngle,
        BackgroundImagePath = string.IsNullOrWhiteSpace(BgImagePath) ? null : BgImagePath,
        ImageFit = BgImageFit,
        BackgroundBlurRadius = (float)BgBlurRadius,
        ForegroundScale = (float)FgScale,
        ForegroundOffsetX = (float)FgOffsetX,
        ForegroundOffsetY = (float)FgOffsetY,
        ProductModeEnabled = ProductModeEnabled,
        ProductPaddingPixels = ProductPadding,
        SoftShadowEnabled = ProductShadowEnabled,
        ShadowIntensity = (float)ProductShadowIntensity,
        ShadowBlur = (float)ProductShadowBlur,
        ProductAlignment = ProductAlignment,
        CustomCanvasWidth = ProductModeEnabled ? Math.Max(64, ProductCanvasWidth) : null,
        CustomCanvasHeight = ProductModeEnabled ? Math.Max(64, ProductCanvasHeight) : null
    };

    private SKBitmap? TryLoadBgImage()
    {
        if (BgMode != BackgroundMode.Image || string.IsNullOrWhiteSpace(BgImagePath) || !File.Exists(BgImagePath))
            return null;
        try { return SKBitmap.Decode(BgImagePath); }
        catch { return null; }
    }

    [RelayCommand]
    public void SetBgColorPreset(string hex)
    {
        BgMode = BackgroundMode.SolidColor;
        BgPrimaryHex = hex;
        if (RgbColor.TryParseHex(hex, out var c))
        {
            BgColorR = c.R;
            BgColorG = c.G;
            BgColorB = c.B;
        }
        RefreshPreviews();
    }

    [RelayCommand]
    public void ApplyRgbColor()
    {
        BgMode = BackgroundMode.SolidColor;
        BgPrimaryHex = new RgbColor(BgColorR, BgColorG, BgColorB).ToHex();
        RefreshPreviews();
    }

    [RelayCommand]
    public void PickBackgroundImage()
    {
        var file = _dialogs.PickBackgroundImageFile();
        if (file is null) return;
        BgImagePath = file;
        BgMode = BackgroundMode.Image;
        RefreshPreviews();
    }

    [RelayCommand]
    public void ApplyProductWhitePreset()
    {
        ProductModeEnabled = true;
        BgMode = BackgroundMode.SolidColor;
        BgPrimaryHex = "#FFFFFF";
        ProductPadding = 40;
        ProductShadowEnabled = true;
        ProductShadowIntensity = 0.30;
        ProductShadowBlur = 20;
        ProductAlignment = ProductAlignment.Center;
        RefreshPreviews();
    }

    [RelayCommand]
    public void ApplyProductTransparentPreset()
    {
        ProductModeEnabled = true;
        BgMode = BackgroundMode.Transparent;
        ProductPadding = 40;
        ProductShadowEnabled = true;
        ProductShadowIntensity = 0.30;
        ProductShadowBlur = 20;
        ProductAlignment = ProductAlignment.Center;
        RefreshPreviews();
    }

    [RelayCommand] public void RefreshCompositePreview() => RefreshPreviews();

    // ─── Export (called from ExportDialog or Quick Export) ────────────────

    public async Task<ExportResult?> ExecuteExportAsync(ExportOptions options)
    {
        if (CurrentDocument is null) return null;
        IsBusy = true;
        BusyStage = $"Exporting {options.Format}...";
        try
        {
            CurrentDocument.EdgeRefinement = BuildEdgeState();
            CurrentDocument.Background = BuildBackgroundState();
            var result = await _exportService.ExportDocumentAsync(CurrentDocument, options, CurrentDocument.Background);

            await _historyRepo.AddAsync(new HistoryRecord
            {
                SourceFileName = CurrentDocument.Metadata.FileName,
                SourcePath = CurrentDocument.Metadata.FilePath,
                OutputFileName = Path.GetFileName(result.OutputPath),
                OutputPath = result.OutputPath,
                Method = ProductModeEnabled ? ProcessingMethod.ProductPhoto :
                         BgMode != BackgroundMode.Transparent ? ProcessingMethod.BackgroundReplaced :
                         ProcessingMethod.ManualBrush,
                OutputFormat = options.Format.ToString().ToUpperInvariant(),
                Width = result.Width,
                Height = result.Height,
                OutputSizeBytes = result.FileSizeBytes,
                Status = ProcessingStatus.Completed
            });
            await RefreshDashboardAsync();
            StatusMessage = $"Exported {Path.GetFileName(result.OutputPath)} ({FileSizeHelper.FormatBytes(result.FileSizeBytes)}).";
            return result;
        }
        catch (AppErrorException ex)
        {
            SetError($"{ex.Message} — {ex.RecoverySuggestion}");
            _dialogs.ShowError("Export Error", ex.Message, ex.RecoverySuggestion);
            return null;
        }
        finally
        {
            IsBusy = false;
            BusyStage = string.Empty;
        }
    }

    // ─── Batch Processing ──────────────────────────────────────────────────

    [RelayCommand]
    public void AddBatchFiles()
    {
        var files = _dialogs.PickImportImages(multiSelect: true);
        foreach (var f in files)
        {
            if (!BatchQueue.Any(b => string.Equals(b.SourcePath, f, StringComparison.OrdinalIgnoreCase)))
                BatchQueue.Add(new BatchItem { SourcePath = f });
        }
        SyncBatchStats();
    }

    [RelayCommand]
    public void AddBatchFolder()
    {
        var folder = _dialogs.PickFolder("Import Folder of Images");
        if (folder is null) return;
        foreach (var f in Directory.EnumerateFiles(folder, "*.*", SearchOption.TopDirectoryOnly)
                     .Where(FormatHelper.IsSupportedImportPath))
        {
            if (!BatchQueue.Any(b => string.Equals(b.SourcePath, f, StringComparison.OrdinalIgnoreCase)))
                BatchQueue.Add(new BatchItem { SourcePath = f });
        }
        SyncBatchStats();
    }

    [RelayCommand]
    public void PickBatchOutputFolder()
    {
        var folder = _dialogs.PickFolder("Select Batch Output Directory");
        if (folder is not null) BatchOutputDirectory = folder;
    }

    [RelayCommand]
    public void RemoveBatchItem(BatchItem? item)
    {
        if (item is not null) BatchQueue.Remove(item);
        SyncBatchStats();
    }

    [RelayCommand]
    public void ClearBatchQueue()
    {
        BatchQueue.Clear();
        SyncBatchStats();
    }

    [RelayCommand]
    public async Task StartBatchAsync()
    {
        if (BatchQueue.Count == 0)
        {
            _dialogs.ShowInfo("Empty Queue", "Add images or import a folder first.");
            return;
        }
        if (BatchMode == BatchProcessingMode.AutomaticAi && !HasValidAiModel)
        {
            _dialogs.ShowInfo("AI Model Required", "Import a local ONNX model first, or switch Batch Mode to Corner Color Auto-Remove.");
            return;
        }

        _batchCts?.Cancel();
        _batchCts = new CancellationTokenSource();
        IsBatchRunning = true;
        IsBatchPaused = false;

        var opts = new BatchJobOptions
        {
            Mode = BatchMode,
            AiModelPath = SelectedInstalledModel?.FilePath,
            ExecutionProvider = Settings.PreferredExecutionProvider,
            CpuThreadLimit = Settings.CpuThreadLimit,
            ColorTolerance = (float)BatchTolerance,
            OutputFormat = BatchOutputFormat,
            OutputDirectory = string.IsNullOrWhiteSpace(BatchOutputDirectory) ? Settings.DefaultOutputDirectory : BatchOutputDirectory,
            FileNameSuffix = BatchSuffix,
            Quality = BatchQuality,
            BackgroundHex = BatchBackgroundHex,
            ConflictResolution = BatchConflictMode,
            MaxConcurrency = BatchConcurrency,
            MaxWorkingDimension = Settings.LowMemoryMode ? 4096 : Settings.MaxWorkingImageDimension
        };

        var progress = new Progress<BatchProgressSnapshot>(snap =>
        {
            BatchTotal = snap.Total;
            BatchCompleted = snap.Completed;
            BatchProcessingCount = snap.Processing;
            BatchFailed = snap.Failed;
            BatchRemaining = snap.Remaining;
            BatchOverallPercent = snap.OverallPercent;
            BatchCurrentFile = string.IsNullOrEmpty(snap.CurrentFileName) ? "—" : snap.CurrentFileName;
        });

        try
        {
            await _batchService.ProcessAsync(BatchQueue.ToList(), opts, progress, _batchCts.Token);
            foreach (var item in BatchQueue.Where(i => i.Status is ProcessingStatus.Completed or ProcessingStatus.Failed))
            {
                await _historyRepo.AddAsync(new HistoryRecord
                {
                    SourceFileName = item.FileName,
                    SourcePath = item.SourcePath,
                    OutputFileName = item.OutputPath is not null ? Path.GetFileName(item.OutputPath) : "",
                    OutputPath = item.OutputPath ?? "",
                    Method = ProcessingMethod.Batch,
                    OutputFormat = BatchOutputFormat.ToString().ToUpperInvariant(),
                    Width = item.Width,
                    Height = item.Height,
                    OutputSizeBytes = item.OutputSizeBytes,
                    Status = item.Status,
                    ErrorMessage = item.ErrorMessage
                });
            }
            StatusMessage = $"Batch finished: {BatchCompleted} completed, {BatchFailed} failed.";
            await RefreshDashboardAsync();
        }
        finally
        {
            IsBatchRunning = false;
            IsBatchPaused = false;
        }
    }

    [RelayCommand]
    public void TogglePauseBatch()
    {
        if (!IsBatchRunning) return;
        if (_batchService.IsPaused) { _batchService.Resume(); IsBatchPaused = false; }
        else { _batchService.Pause(); IsBatchPaused = true; }
    }

    [RelayCommand] public void CancelBatch() => _batchCts?.Cancel();

    [RelayCommand]
    public async Task RetryFailedBatchAsync()
    {
        if (!BatchQueue.Any(b => b.Status is ProcessingStatus.Failed or ProcessingStatus.Cancelled)) return;
        await StartBatchAsync();
    }

    private void SyncBatchStats()
    {
        BatchTotal = BatchQueue.Count;
        BatchCompleted = BatchQueue.Count(b => b.Status == ProcessingStatus.Completed);
        BatchFailed = BatchQueue.Count(b => b.Status == ProcessingStatus.Failed);
        BatchRemaining = BatchQueue.Count(b => b.Status == ProcessingStatus.Pending);
    }

    // ─── Projects, History, Library, Dashboard, Help, Settings ─────────────

    [RelayCommand]
    public async Task SaveProjectAsync()
    {
        if (CurrentDocument is null)
        {
            _dialogs.ShowInfo("No Image", "Import an image before saving a project.");
            return;
        }
        var suggested = Path.GetFileNameWithoutExtension(CurrentDocument.Metadata.FileName);
        var path = string.IsNullOrEmpty(CurrentProjectPath)
            ? _dialogs.PickSaveProjectFile(suggested)
            : CurrentProjectPath;
        if (path is null) return;

        var proj = new ProjectDocument
        {
            ProjectName = Path.GetFileNameWithoutExtension(path),
            SourceImagePath = CurrentDocument.Metadata.FilePath,
            SourceSha256 = CurrentDocument.Metadata.Sha256Hash,
            OriginalWidth = CurrentDocument.Metadata.OriginalWidth,
            OriginalHeight = CurrentDocument.Metadata.OriginalHeight,
            LastActivePage = CurrentPage.ToString(),
            Adjustments = CurrentDocument.Adjustments,
            EdgeRefinement = BuildEdgeState(),
            Background = BuildBackgroundState()
        };
        await _projectService.SaveProjectAsync(path, proj, CurrentDocument.Mask);
        CurrentProjectPath = path;
        CurrentDocument.IsDirty = false;
        await RefreshRecentProjectsAsync();
        StatusMessage = $"Saved project {Path.GetFileName(path)}.";
    }

    [RelayCommand]
    public async Task OpenProjectAsync(string? explicitPath = null)
    {
        var path = explicitPath ?? _dialogs.PickOpenProjectFile();
        if (path is null) return;
        try
        {
            var (proj, mask, sourceExists) = await _projectService.LoadProjectAsync(path);
            if (!sourceExists)
            {
                var relink = _dialogs.Confirm("Source Image Missing",
                    $"Original image not found:\n{proj.SourceImagePath}\n\nWould you like to locate the moved source file?");
                if (!relink) return;
                var picked = _dialogs.PickImportImages(false);
                if (picked.Length == 0) return;
                proj.SourceImagePath = picked[0];
            }

            await LoadImageFileAsync(proj.SourceImagePath);
            if (CurrentDocument is not null && mask is not null &&
                mask.Width == CurrentDocument.Width && mask.Height == CurrentDocument.Height)
            {
                CurrentDocument.Mask.CopyFrom(mask);
            }
            if (CurrentDocument is not null)
            {
                CurrentDocument.Adjustments = proj.Adjustments;
                AdjBrightness = proj.Adjustments.Brightness;
                AdjContrast = proj.Adjustments.Contrast;
                AdjSaturation = proj.Adjustments.Saturation;
                AdjExposure = proj.Adjustments.Exposure;
                BgMode = proj.Background.Mode;
                BgPrimaryHex = proj.Background.PrimaryColorHex;
                BgSecondaryHex = proj.Background.SecondaryColorHex;
                BgGradientAngle = proj.Background.GradientAngleDegrees;
                BgImagePath = proj.Background.BackgroundImagePath ?? string.Empty;
                ProductModeEnabled = proj.Background.ProductModeEnabled;
                EdgeSmoothRadius = proj.EdgeRefinement.SmoothRadius;
                EdgeFeatherRadius = proj.EdgeRefinement.FeatherRadius;
                EdgeExpandContract = proj.EdgeRefinement.ExpandContractPixels;
                EdgeHairRefinement = proj.EdgeRefinement.HairRefinementEnabled;
                CurrentProjectPath = path;
                RefreshPreviews();
            }
            StatusMessage = $"Opened project {proj.ProjectName}.";
        }
        catch (AppErrorException ex)
        {
            _dialogs.ShowError("Project Error", ex.Message, ex.RecoverySuggestion);
        }
    }

    [RelayCommand]
    public async Task RefreshDashboardAsync()
    {
        DashboardStats = await _historyRepo.GetStatsAsync();
        RecentExports.Clear();
        foreach (var r in await _historyRepo.QueryAsync(limit: 8))
            RecentExports.Add(r);
        RecentProjects.Clear();
        foreach (var p in await _projectService.GetRecentProjectsAsync(12))
            RecentProjects.Add(p);
    }

    [RelayCommand]
    public async Task RefreshHistoryAsync()
    {
        HistoryItems.Clear();
        foreach (var r in await _historyRepo.QueryAsync(HistorySearch, limit: 300))
            HistoryItems.Add(r);
    }

    [RelayCommand]
    public async Task DeleteSelectedHistoryAsync()
    {
        if (SelectedHistoryItem is null) return;
        await _historyRepo.DeleteAsync(SelectedHistoryItem.Id);
        await RefreshHistoryAsync();
        await RefreshDashboardAsync();
    }

    [RelayCommand]
    public async Task ClearAllHistoryAsync()
    {
        if (!_dialogs.Confirm("Clear History", "Clear all local processing history records? Exported image files will NOT be deleted."))
            return;
        await _historyRepo.ClearAllAsync();
        await RefreshHistoryAsync();
        await RefreshDashboardAsync();
        StatusMessage = "Processing history cleared.";
    }

    [RelayCommand]
    public void OpenSelectedHistoryFolder()
    {
        if (SelectedHistoryItem is null) return;
        var target = File.Exists(SelectedHistoryItem.OutputPath) ? SelectedHistoryItem.OutputPath : SelectedHistoryItem.SourcePath;
        _dialogs.OpenFolderInExplorer(target);
    }

    [RelayCommand]
    public async Task ReopenSelectedHistoryOutputAsync()
    {
        if (SelectedHistoryItem is null) return;
        var target = File.Exists(SelectedHistoryItem.OutputPath) ? SelectedHistoryItem.OutputPath : SelectedHistoryItem.SourcePath;
        if (File.Exists(target)) await LoadImageFileAsync(target);
    }

    [RelayCommand]
    public async Task RefreshLibraryAsync()
    {
        LibraryItems.Clear();
        foreach (var item in await _libraryRepo.QueryAsync(LibrarySearch, LibraryFormatFilter))
            LibraryItems.Add(item);
    }

    [RelayCommand]
    public async Task AddToLibraryAsync()
    {
        var files = _dialogs.PickImportImages(multiSelect: true);
        foreach (var f in files)
        {
            try
            {
                var info = _imageLoader.Inspect(f);
                await _libraryRepo.UpsertAsync(new LibraryItem
                {
                    FilePath = f,
                    FileName = info.FileName,
                    Format = info.FormatName,
                    Width = info.OriginalWidth,
                    Height = info.OriginalHeight,
                    FileSizeBytes = info.OriginalFileSizeBytes,
                    HasAlpha = info.OriginalHasAlpha
                });
            }
            catch { /* skip invalid */ }
        }
        await RefreshLibraryAsync();
    }

    [RelayCommand]
    public async Task OpenSelectedLibraryImageAsync()
    {
        if (SelectedLibraryItem is not null && File.Exists(SelectedLibraryItem.FilePath))
            await LoadImageFileAsync(SelectedLibraryItem.FilePath);
    }

    [RelayCommand]
    public async Task RemoveSelectedLibraryItemAsync()
    {
        if (SelectedLibraryItem is null) return;
        await _libraryRepo.DeleteAsync(SelectedLibraryItem.Id);
        await RefreshLibraryAsync();
    }

    [RelayCommand]
    public async Task RefreshRecentProjectsAsync()
    {
        RecentProjects.Clear();
        foreach (var p in await _projectService.GetRecentProjectsAsync(50))
            RecentProjects.Add(p);
    }

    [RelayCommand]
    public async Task OpenSelectedRecentProjectAsync()
    {
        if (SelectedRecentProject is not null)
            await OpenProjectAsync(SelectedRecentProject.ProjectPath);
    }

    [RelayCommand]
    public async Task RemoveSelectedRecentProjectAsync()
    {
        if (SelectedRecentProject is null) return;
        await _projectService.RemoveRecentProjectAsync(SelectedRecentProject.Id);
        await RefreshRecentProjectsAsync();
    }

    [RelayCommand]
    public void RefreshHelpTopics()
    {
        FilteredHelpTopics.Clear();
        foreach (var t in _helpService.Search(HelpSearch))
            FilteredHelpTopics.Add(t);
    }

    partial void OnHelpSearchChanged(string value) => RefreshHelpTopics();
    partial void OnHistorySearchChanged(string value) => _ = RefreshHistoryAsync();
    partial void OnLibrarySearchChanged(string value) => _ = RefreshLibraryAsync();
    partial void OnLibraryFormatFilterChanged(string value) => _ = RefreshLibraryAsync();

    // Settings
    [RelayCommand]
    public async Task SaveSettingsAsync()
    {
        await _settingsService.SaveAsync(Settings);
        ThemeManager.ApplyTheme(Settings.Theme);
        _localization.SetLanguage(Settings.Language);
        CurrentDocument?.History.UpdateLimits(Settings.UndoMaxSteps, Settings.UndoHistoryLimitMegabytes * 1024L * 1024L);
        RefreshInstalledModels();
        OnPropertyChanged(nameof(OfflineBadgeText));
        OnPropertyChanged(nameof(AppBrandingText));
        OnPropertyChanged(nameof(AppTaglineText));
        StatusMessage = "Settings saved.";
    }

    [RelayCommand]
    public async Task ResetSettingsAsync()
    {
        if (!_dialogs.Confirm("Reset Preferences", "Reset all Background Eraser Pro preferences to defaults?")) return;
        Settings = await _settingsService.ResetToDefaultsAsync();
        ThemeManager.ApplyTheme(Settings.Theme);
        _localization.SetLanguage(Settings.Language);
        StatusMessage = "Preferences reset to defaults.";
    }

    [RelayCommand]
    public void PickDefaultOutputDirectory()
    {
        var dir = _dialogs.PickFolder("Default Export Folder");
        if (dir is not null) Settings.DefaultOutputDirectory = dir;
    }

    [RelayCommand]
    public void PickAiModelsDirectory()
    {
        var dir = _dialogs.PickFolder("AI Models Folder");
        if (dir is not null)
        {
            Settings.AiModelsDirectory = dir;
            RefreshInstalledModels();
        }
    }

    [RelayCommand] public void OpenWebsite() => _dialogs.OpenFileOrUrl(AppIdentity.Website);
    [RelayCommand] public void EmailSupport() => _dialogs.OpenFileOrUrl($"mailto:{AppIdentity.SupportEmail}");

    private void ResetSlidersToDoc()
    {
        AdjBrightness = AdjContrast = AdjSaturation = AdjExposure = 0;
        ResetEdgeRefinement();
        BgMode = BackgroundMode.Transparent;
        ProductModeEnabled = false;
        FgScale = 1.0;
        FgOffsetX = 0;
        FgOffsetY = 0;
    }

    private void SetError(string message) => ErrorBannerMessage = message;

    public void Dispose()
    {
        _aiCts?.Cancel();
        _batchCts?.Cancel();
        CurrentDocument?.Dispose();
        _aiSegmentation.Dispose();
    }
}
