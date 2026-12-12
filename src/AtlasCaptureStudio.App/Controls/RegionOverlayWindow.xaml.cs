using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AtlasCaptureStudio.Services;

namespace AtlasCaptureStudio.Controls;

public partial class RegionOverlayWindow : Window
{
    private readonly TaskCompletionSource<ScreenRect?> _result = new();
    private Point _origin;
    private bool _dragging;

    public RegionOverlayWindow()
    {
        InitializeComponent();
        KeyDown += OnKeyDown;
    }

    public static Task<ScreenRect?> PickAsync()
    {
        var window = new RegionOverlayWindow
        {
            Left = SystemParameters.VirtualScreenLeft,
            Top = SystemParameters.VirtualScreenTop,
            Width = Math.Max(1, SystemParameters.VirtualScreenWidth),
            Height = Math.Max(1, SystemParameters.VirtualScreenHeight),
        };
        window.Show();
        window.Activate();
        return window._result.Task;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        _dragging = true;
        _origin = e.GetPosition(this);
        Selection.Visibility = Visibility.Visible;
        CaptureMouse();
        UpdateSelection(_origin);
        base.OnMouseLeftButtonDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging)
        {
            UpdateSelection(e.GetPosition(this));
        }

        base.OnMouseMove(e);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_dragging)
        {
            _dragging = false;
            ReleaseMouseCapture();
            Finish(Confirm());
        }

        base.OnMouseLeftButtonUp(e);
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Finish(null);
        }
        else if (e.Key == Key.Enter)
        {
            Finish(Confirm());
        }
    }

    private ScreenRect? Confirm()
    {
        var width = (int)Math.Round(Selection.Width);
        var height = (int)Math.Round(Selection.Height);
        if (width < 2 || height < 2)
        {
            return null;
        }

        return new ScreenRect(
            (int)Math.Round(Left + Canvas.GetLeft(Selection)),
            (int)Math.Round(Top + Canvas.GetTop(Selection)),
            width,
            height);
    }

    private void UpdateSelection(Point current)
    {
        var x = Math.Min(_origin.X, current.X);
        var y = Math.Min(_origin.Y, current.Y);
        var width = Math.Abs(current.X - _origin.X);
        var height = Math.Abs(current.Y - _origin.Y);
        Canvas.SetLeft(Selection, x);
        Canvas.SetTop(Selection, y);
        Selection.Width = width;
        Selection.Height = height;
        SizeLabel.Text = $"{Math.Round(width)} × {Math.Round(height)}";
    }

    private void Finish(ScreenRect? rect)
    {
        if (_result.TrySetResult(rect))
        {
            Close();
        }
    }
}
