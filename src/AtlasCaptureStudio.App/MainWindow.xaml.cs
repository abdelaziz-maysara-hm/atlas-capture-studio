using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using AtlasCaptureStudio.ViewModels;

namespace AtlasCaptureStudio;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        // A sidebar click raises RequestBringIntoView. Handling it on the radio button
        // stops the ScrollViewer from jumping back to the top.
        EventManager.RegisterClassHandler(
            typeof(RadioButton),
            FrameworkElement.RequestBringIntoViewEvent,
            new RequestBringIntoViewEventHandler(SuppressNavBringIntoView));
        NavScroller.AddHandler(FrameworkElement.RequestBringIntoViewEvent, new RequestBringIntoViewEventHandler(SuppressNavBringIntoView), handledEventsToo: true);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (PresentationSource.FromVisual(this) is HwndSource source && DataContext is ShellViewModel shell)
        {
            source.AddHook(Hook);
            shell.AttachWindow(source.Handle);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        if (DataContext is ShellViewModel shell)
        {
            shell.DetachWindow();
        }

        base.OnClosed(e);
    }

    private void SuppressNavBringIntoView(object sender, RequestBringIntoViewEventArgs e)
    {
        if (sender is RadioButton { GroupName: "tools" } || ReferenceEquals(sender, NavScroller))
        {
            e.Handled = true;
        }
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (DataContext is not ShellViewModel shell)
        {
            return IntPtr.Zero;
        }

        if (msg == Services.WindowTools.WmHotkey)
        {
            shell.OnHotkey();
            handled = true;
        }
        else if (msg == Services.WindowTools.WmClipboardUpdate)
        {
            shell.OnClipboardChanged();
        }

        return IntPtr.Zero;
    }
}
