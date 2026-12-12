using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AtlasCaptureStudio.Core.Imaging;
using AtlasCaptureStudio.ViewModels;

namespace AtlasCaptureStudio.Controls;

public partial class PixelCanvas : UserControl
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(ImageSource), typeof(PixelCanvas), new PropertyMetadata(null, (d, _) => ((PixelCanvas)d).Picture.Source = ((PixelCanvas)d).Source));

    public static readonly DependencyProperty CommitCommandProperty = DependencyProperty.Register(
        nameof(CommitCommand), typeof(ICommand), typeof(PixelCanvas));

    public static readonly DependencyProperty PenModeProperty = DependencyProperty.Register(
        nameof(PenMode), typeof(bool), typeof(PixelCanvas));

    private readonly List<double> _points = [];
    private Point _start;
    private bool _drag;

    public PixelCanvas()
    {
        InitializeComponent();
        MouseLeftButtonDown += OnDown;
        MouseMove += OnMove;
        MouseLeftButtonUp += OnUp;
    }

    public ImageSource? Source
    {
        get => (ImageSource?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public ICommand? CommitCommand
    {
        get => (ICommand?)GetValue(CommitCommandProperty);
        set => SetValue(CommitCommandProperty, value);
    }

    public bool PenMode
    {
        get => (bool)GetValue(PenModeProperty);
        set => SetValue(PenModeProperty, value);
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        if (Source is not BitmapSource)
        {
            return;
        }

        _drag = true;
        _start = e.GetPosition(Root);
        _points.Clear();
        AddPoint(_start);
        Rubber.Visibility = PenMode ? Visibility.Collapsed : Visibility.Visible;
        Ink.Visibility = PenMode ? Visibility.Visible : Visibility.Collapsed;
        Ink.Points.Clear();
        if (PenMode)
        {
            Ink.Points.Add(_start);
        }

        CaptureMouse();
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (!_drag)
        {
            return;
        }

        var point = e.GetPosition(Root);
        if (PenMode)
        {
            Ink.Points.Add(point);
            AddPoint(point);
            return;
        }

        var x = Math.Min(_start.X, point.X);
        var y = Math.Min(_start.Y, point.Y);
        Canvas.SetLeft(Rubber, x);
        Canvas.SetTop(Rubber, y);
        Rubber.Width = Math.Abs(point.X - _start.X);
        Rubber.Height = Math.Abs(point.Y - _start.Y);
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (!_drag)
        {
            return;
        }

        _drag = false;
        ReleaseMouseCapture();
        Rubber.Visibility = Visibility.Collapsed;
        Ink.Visibility = Visibility.Collapsed;
        var end = e.GetPosition(Root);
        AddPoint(end);
        if (Source is not BitmapSource bitmap || CommitCommand is null)
        {
            return;
        }

        var start = ToPixel(_start, bitmap);
        var finish = ToPixel(end, bitmap);
        if (!start.Inside && !finish.Inside)
        {
            return;
        }

        var gesture = new StrokeGesture
        {
            X = start.X,
            Y = start.Y,
            X2 = finish.X,
            Y2 = finish.Y,
            Points = _points.ToArray(),
        };
        if (CommitCommand.CanExecute(gesture))
        {
            CommitCommand.Execute(gesture);
        }
    }

    private void AddPoint(Point view)
    {
        if (Source is not BitmapSource bitmap)
        {
            return;
        }

        var pixel = ToPixel(view, bitmap);
        _points.Add(pixel.X);
        _points.Add(pixel.Y);
    }

    private PixelPoint ToPixel(Point view, BitmapSource bitmap) =>
        ImageCoordinateMap.ToPixel(view.X, view.Y, Root.ActualWidth, Root.ActualHeight, bitmap.PixelWidth, bitmap.PixelHeight);
}
