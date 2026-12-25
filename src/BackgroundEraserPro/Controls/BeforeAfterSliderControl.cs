using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace BackgroundEraserPro.Controls;

/// <summary>
/// Draggable before/after image comparison curtain control with checkerboard transparency backdrop.
/// </summary>
public sealed class BeforeAfterSliderControl : Grid
{
    public static readonly DependencyProperty BeforeImageProperty =
        DependencyProperty.Register(nameof(BeforeImage), typeof(BitmapSource), typeof(BeforeAfterSliderControl),
            new PropertyMetadata(null, OnVisualChanged));

    public static readonly DependencyProperty AfterImageProperty =
        DependencyProperty.Register(nameof(AfterImage), typeof(BitmapSource), typeof(BeforeAfterSliderControl),
            new PropertyMetadata(null, OnVisualChanged));

    public static readonly DependencyProperty SplitRatioProperty =
        DependencyProperty.Register(nameof(SplitRatio), typeof(double), typeof(BeforeAfterSliderControl),
            new PropertyMetadata(0.5, OnVisualChanged));

    public BitmapSource? BeforeImage
    {
        get => (BitmapSource?)GetValue(BeforeImageProperty);
        set => SetValue(BeforeImageProperty, value);
    }

    public BitmapSource? AfterImage
    {
        get => (BitmapSource?)GetValue(AfterImageProperty);
        set => SetValue(AfterImageProperty, value);
    }

    public double SplitRatio
    {
        get => (double)GetValue(SplitRatioProperty);
        set => SetValue(SplitRatioProperty, value);
    }

    private readonly Border _checkerBg;
    private readonly Image _afterImg;
    private readonly Image _beforeImg;
    private readonly RectangleGeometry _beforeClip = new();
    private readonly Line _dividerLine;
    private readonly Border _handle;
    private readonly Canvas _overlay;
    private bool _dragging;

    public BeforeAfterSliderControl()
    {
        ClipToBounds = true;
        Cursor = Cursors.SizeWE;

        _checkerBg = new Border();
        _checkerBg.SetResourceReference(Border.BackgroundProperty, "CheckerboardBrush");
        _afterImg = new Image { Stretch = Stretch.Uniform };
        _beforeImg = new Image { Stretch = Stretch.Uniform, Clip = _beforeClip };

        _overlay = new Canvas();
        _dividerLine = new Line
        {
            Stroke = new SolidColorBrush(Color.FromRgb(255, 210, 30)),
            StrokeThickness = 2.5
        };
        _handle = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(15),
            Background = new SolidColorBrush(Color.FromRgb(13, 124, 255)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(255, 210, 30)),
            BorderThickness = new Thickness(2),
            Child = new TextBlock
            {
                Text = "⇄",
                Foreground = Brushes.White,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        var beforeBadge = MakeLabel("ORIGINAL");
        var afterBadge = MakeLabel("RESULT");
        beforeBadge.HorizontalAlignment = HorizontalAlignment.Left;
        beforeBadge.VerticalAlignment = VerticalAlignment.Top;
        beforeBadge.Margin = new Thickness(12);
        afterBadge.HorizontalAlignment = HorizontalAlignment.Right;
        afterBadge.VerticalAlignment = VerticalAlignment.Top;
        afterBadge.Margin = new Thickness(12);

        _overlay.Children.Add(_dividerLine);
        _overlay.Children.Add(_handle);

        Children.Add(_checkerBg);
        Children.Add(_afterImg);
        Children.Add(_beforeImg);
        Children.Add(_overlay);
        Children.Add(beforeBadge);
        Children.Add(afterBadge);

        SizeChanged += (_, _) => UpdateLayoutClip();
        MouseLeftButtonDown += (_, e) => { _dragging = true; CaptureMouse(); SetSplitFromPoint(e.GetPosition(this)); };
        MouseMove += (_, e) => { if (_dragging) SetSplitFromPoint(e.GetPosition(this)); };
        MouseLeftButtonUp += (_, _) => { _dragging = false; ReleaseMouseCapture(); };
    }

    private static Border MakeLabel(string text) => new()
    {
        Background = new SolidColorBrush(Color.FromArgb(180, 10, 22, 40)),
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(8, 3, 8, 3),
        IsHitTestVisible = false,
        Child = new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 10, FontWeight = FontWeights.SemiBold }
    };

    private static void OnVisualChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var ctl = (BeforeAfterSliderControl)d;
        ctl._beforeImg.Source = ctl.BeforeImage;
        ctl._afterImg.Source = ctl.AfterImage;
        ctl.UpdateLayoutClip();
    }

    private void SetSplitFromPoint(Point pt)
    {
        if (ActualWidth <= 1) return;
        SplitRatio = Math.Clamp(pt.X / ActualWidth, 0.02, 0.98);
    }

    private void UpdateLayoutClip()
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        double x = w * Math.Clamp(SplitRatio, 0, 1);
        _beforeClip.Rect = new Rect(0, 0, x, h);
        _dividerLine.X1 = x;
        _dividerLine.X2 = x;
        _dividerLine.Y1 = 0;
        _dividerLine.Y2 = h;
        Canvas.SetLeft(_handle, x - 15);
        Canvas.SetTop(_handle, h / 2.0 - 15);
    }
}
