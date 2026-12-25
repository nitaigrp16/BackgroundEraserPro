using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using BackgroundEraserPro.Core.Models;

namespace BackgroundEraserPro.Controls;

/// <summary>
/// Interactive transparent checkerboard editing canvas supporting zoom, pan, fit-to-screen,
/// 1:1 actual pixels, drag-and-drop import, circular brush cursor preview, eraser/restore
/// stroke capture, magic eraser click, and eyedropper color sampling.
/// The checkerboard is strictly a visualization brush — never embedded in exported images.
/// </summary>
public sealed class TransparentCanvasControl : Grid
{
    public static readonly DependencyProperty ImageSourceProperty =
        DependencyProperty.Register(nameof(ImageSource), typeof(BitmapSource), typeof(TransparentCanvasControl),
            new PropertyMetadata(null, OnImageSourceChanged));

    public static readonly DependencyProperty ActiveToolProperty =
        DependencyProperty.Register(nameof(ActiveTool), typeof(ManualToolType), typeof(TransparentCanvasControl),
            new PropertyMetadata(ManualToolType.None, OnToolChanged));

    public static readonly DependencyProperty BrushSizeProperty =
        DependencyProperty.Register(nameof(BrushSize), typeof(double), typeof(TransparentCanvasControl),
            new PropertyMetadata(36.0, OnBrushVisualChanged));

    public static readonly DependencyProperty ZoomLevelProperty =
        DependencyProperty.Register(nameof(ZoomLevel), typeof(double), typeof(TransparentCanvasControl),
            new PropertyMetadata(1.0, OnZoomChanged));

    public static readonly DependencyProperty ShowCheckerboardProperty =
        DependencyProperty.Register(nameof(ShowCheckerboard), typeof(bool), typeof(TransparentCanvasControl),
            new PropertyMetadata(true, OnCheckerChanged));

    public BitmapSource? ImageSource
    {
        get => (BitmapSource?)GetValue(ImageSourceProperty);
        set => SetValue(ImageSourceProperty, value);
    }

    public ManualToolType ActiveTool
    {
        get => (ManualToolType)GetValue(ActiveToolProperty);
        set => SetValue(ActiveToolProperty, value);
    }

    public double BrushSize
    {
        get => (double)GetValue(BrushSizeProperty);
        set => SetValue(BrushSizeProperty, value);
    }

    public double ZoomLevel
    {
        get => (double)GetValue(ZoomLevelProperty);
        set => SetValue(ZoomLevelProperty, value);
    }

    public bool ShowCheckerboard
    {
        get => (bool)GetValue(ShowCheckerboardProperty);
        set => SetValue(ShowCheckerboardProperty, value);
    }

    public event EventHandler<IReadOnlyList<(float X, float Y)>>? BrushStrokeCompleted;
    public event EventHandler<(int X, int Y)>? CanvasPointClicked;
    public event EventHandler<string[]>? FilesDropped;

    private readonly Border _checkerBorder;
    private readonly Image _image;
    private readonly ScaleTransform _scaleTransform = new(1, 1);
    private readonly TranslateTransform _translateTransform = new(0, 0);
    private readonly Canvas _overlayCanvas;
    private readonly Ellipse _brushCursor;

    private readonly List<(float X, float Y)> _activeStroke = [];
    private bool _isDrawing;
    private bool _isPanning;
    private Point _panStart;
    private Vector _panOrigin;
    private bool _fitOnNextLoad = true;

    public TransparentCanvasControl()
    {
        ClipToBounds = true;
        AllowDrop = true;
        Background = Brushes.Transparent;

        var group = new TransformGroup();
        group.Children.Add(_scaleTransform);
        group.Children.Add(_translateTransform);

        _checkerBorder = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            RenderTransform = group,
            SnapsToDevicePixels = true
        };
        _checkerBorder.SetResourceReference(Border.BackgroundProperty, "CheckerboardBrush");

        _image = new Image
        {
            Stretch = Stretch.None,
            SnapsToDevicePixels = true
        };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.NearestNeighbor);
        _checkerBorder.Child = _image;

        _overlayCanvas = new Canvas { IsHitTestVisible = false };
        _brushCursor = new Ellipse
        {
            Stroke = Brushes.White,
            StrokeThickness = 1.6,
            Fill = new SolidColorBrush(Color.FromArgb(24, 13, 124, 255)),
            Visibility = Visibility.Collapsed,
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 3,
                ShadowDepth = 0,
                Opacity = 0.85
            }
        };
        _overlayCanvas.Children.Add(_brushCursor);

        Children.Add(_checkerBorder);
        Children.Add(_overlayCanvas);

        SizeChanged += (_, _) => { if (_fitOnNextLoad && ImageSource is not null) FitToScreen(); };
        MouseWheel += OnMouseWheelZoom;
        MouseLeftButtonDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseUp;
        MouseRightButtonDown += OnPanStart;
        MouseRightButtonUp += OnPanEnd;
        MouseLeave += (_, _) => _brushCursor.Visibility = Visibility.Collapsed;
        DragOver += OnDragOverFiles;
        Drop += OnDropFiles;
    }

    public void FitToScreen()
    {
        if (ImageSource is null || ActualWidth <= 10 || ActualHeight <= 10)
        {
            _fitOnNextLoad = true;
            return;
        }
        _fitOnNextLoad = false;
        double pad = 28;
        double sx = (ActualWidth - pad) / Math.Max(1, ImageSource.PixelWidth);
        double sy = (ActualHeight - pad) / Math.Max(1, ImageSource.PixelHeight);
        double zoom = Math.Clamp(Math.Min(sx, sy), 0.05, 8.0);
        ZoomLevel = zoom;
        CenterImage();
    }

    public void ActualPixels()
    {
        ZoomLevel = 1.0;
        CenterImage();
    }

    public void ZoomIn() => ZoomLevel = Math.Clamp(ZoomLevel * 1.25, 0.05, 16.0);
    public void ZoomOut() => ZoomLevel = Math.Clamp(ZoomLevel / 1.25, 0.05, 16.0);

    public void CenterImage()
    {
        if (ImageSource is null) return;
        double dw = ImageSource.PixelWidth * ZoomLevel;
        double dh = ImageSource.PixelHeight * ZoomLevel;
        _translateTransform.X = (ActualWidth - dw) / 2.0;
        _translateTransform.Y = (ActualHeight - dh) / 2.0;
    }

    private static void OnImageSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var ctl = (TransparentCanvasControl)d;
        var prev = e.OldValue as BitmapSource;
        var next = e.NewValue as BitmapSource;
        ctl._image.Source = next;
        if (next is null)
        {
            ctl._checkerBorder.Width = 0;
            ctl._checkerBorder.Height = 0;
            ctl._fitOnNextLoad = true;
            return;
        }
        ctl._checkerBorder.Width = next.PixelWidth;
        ctl._checkerBorder.Height = next.PixelHeight;
        if (prev is null || prev.PixelWidth != next.PixelWidth || prev.PixelHeight != next.PixelHeight)
        {
            ctl.FitToScreen();
        }
    }

    private static void OnZoomChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var ctl = (TransparentCanvasControl)d;
        double z = Math.Clamp((double)e.NewValue, 0.05, 16.0);
        ctl._scaleTransform.ScaleX = z;
        ctl._scaleTransform.ScaleY = z;
        RenderOptions.SetBitmapScalingMode(ctl._image, z >= 2.0 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        ctl.UpdateBrushCursorSize();
    }

    private static void OnToolChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var ctl = (TransparentCanvasControl)d;
        var tool = (ManualToolType)e.NewValue;
        ctl.Cursor = tool switch
        {
            ManualToolType.EraserBrush or ManualToolType.RestoreBrush => Cursors.None,
            ManualToolType.MagicEraser or ManualToolType.ColorPicker => Cursors.Cross,
            ManualToolType.Pan => Cursors.Hand,
            _ => Cursors.Arrow
        };
        if (tool is not (ManualToolType.EraserBrush or ManualToolType.RestoreBrush))
            ctl._brushCursor.Visibility = Visibility.Collapsed;
    }

    private static void OnBrushVisualChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((TransparentCanvasControl)d).UpdateBrushCursorSize();

    private static void OnCheckerChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var ctl = (TransparentCanvasControl)d;
        if ((bool)e.NewValue)
            ctl._checkerBorder.SetResourceReference(Border.BackgroundProperty, "CheckerboardBrush");
        else
            ctl._checkerBorder.Background = Brushes.Transparent;
    }

    private void UpdateBrushCursorSize()
    {
        double diam = Math.Max(4, BrushSize * ZoomLevel);
        _brushCursor.Width = diam;
        _brushCursor.Height = diam;
        _brushCursor.Stroke = ActiveTool == ManualToolType.RestoreBrush
            ? new SolidColorBrush(Color.FromRgb(46, 160, 67))
            : new SolidColorBrush(Color.FromRgb(255, 210, 30));
    }

    private Point ScreenToImage(Point screenPt)
    {
        double ix = (screenPt.X - _translateTransform.X) / Math.Max(0.001, ZoomLevel);
        double iy = (screenPt.Y - _translateTransform.Y) / Math.Max(0.001, ZoomLevel);
        return new Point(ix, iy);
    }

    private void OnMouseWheelZoom(object sender, MouseWheelEventArgs e)
    {
        if (ImageSource is null) return;
        Point mouse = e.GetPosition(this);
        Point before = ScreenToImage(mouse);
        double factor = e.Delta > 0 ? 1.15 : 1.0 / 1.15;
        ZoomLevel = Math.Clamp(ZoomLevel * factor, 0.05, 16.0);
        _translateTransform.X = mouse.X - before.X * ZoomLevel;
        _translateTransform.Y = mouse.Y - before.Y * ZoomLevel;
        e.Handled = true;
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (ImageSource is null) return;
        Point pos = e.GetPosition(this);

        if (ActiveTool == ManualToolType.Pan)
        {
            _isPanning = true;
            _panStart = pos;
            _panOrigin = new Vector(_translateTransform.X, _translateTransform.Y);
            CaptureMouse();
            return;
        }

        Point imgPt = ScreenToImage(pos);
        if (ActiveTool is ManualToolType.EraserBrush or ManualToolType.RestoreBrush)
        {
            _isDrawing = true;
            _activeStroke.Clear();
            _activeStroke.Add(((float)imgPt.X, (float)imgPt.Y));
            CaptureMouse();
            return;
        }

        if (ActiveTool is ManualToolType.MagicEraser or ManualToolType.ColorPicker)
        {
            int ix = Math.Clamp((int)Math.Floor(imgPt.X), 0, ImageSource.PixelWidth - 1);
            int iy = Math.Clamp((int)Math.Floor(imgPt.Y), 0, ImageSource.PixelHeight - 1);
            CanvasPointClicked?.Invoke(this, (ix, iy));
        }
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        Point pos = e.GetPosition(this);

        if (ActiveTool is ManualToolType.EraserBrush or ManualToolType.RestoreBrush && ImageSource is not null)
        {
            UpdateBrushCursorSize();
            Canvas.SetLeft(_brushCursor, pos.X - _brushCursor.Width / 2.0);
            Canvas.SetTop(_brushCursor, pos.Y - _brushCursor.Height / 2.0);
            _brushCursor.Visibility = Visibility.Visible;
        }

        if (_isPanning)
        {
            Vector delta = pos - _panStart;
            _translateTransform.X = _panOrigin.X + delta.X;
            _translateTransform.Y = _panOrigin.Y + delta.Y;
            return;
        }

        if (_isDrawing && ImageSource is not null)
        {
            Point imgPt = ScreenToImage(pos);
            _activeStroke.Add(((float)imgPt.X, (float)imgPt.Y));
        }
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_isPanning)
        {
            _isPanning = false;
            ReleaseMouseCapture();
            return;
        }

        if (_isDrawing)
        {
            _isDrawing = false;
            ReleaseMouseCapture();
            if (_activeStroke.Count > 0)
            {
                var stroke = _activeStroke.ToArray();
                _activeStroke.Clear();
                BrushStrokeCompleted?.Invoke(this, stroke);
            }
        }
    }

    private void OnPanStart(object sender, MouseButtonEventArgs e)
    {
        _isPanning = true;
        _panStart = e.GetPosition(this);
        _panOrigin = new Vector(_translateTransform.X, _translateTransform.Y);
        CaptureMouse();
    }

    private void OnPanEnd(object sender, MouseButtonEventArgs e)
    {
        if (_isPanning)
        {
            _isPanning = false;
            ReleaseMouseCapture();
        }
    }

    private static void OnDragOverFiles(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
            e.Effects = DragDropEffects.Copy;
        else
            e.Effects = DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDropFiles(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            FilesDropped?.Invoke(this, files);
    }
}
