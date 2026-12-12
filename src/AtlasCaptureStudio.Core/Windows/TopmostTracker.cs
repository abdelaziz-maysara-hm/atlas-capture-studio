namespace AtlasCaptureStudio.Core.Windows;

public static class TopmostFlags
{
    public const int HwndTopmost = -1;
    public const int HwndNotTopmost = -2;
    public const uint NoMove = 0x0002;
    public const uint NoSize = 0x0001;
    public const uint NoActivate = 0x0010;

    public static (nint InsertAfter, uint Flags) For(bool topmost) =>
        topmost
            ? ((nint)HwndTopmost, NoMove | NoSize | NoActivate)
            : ((nint)HwndNotTopmost, NoMove | NoSize | NoActivate);
}

public sealed class TopmostTracker
{
    private readonly HashSet<nint> _pinned = [];

    public IReadOnlyCollection<nint> Pinned => _pinned.ToArray();

    public bool IsPinned(nint hwnd) => _pinned.Contains(hwnd);

    public bool Toggle(nint hwnd)
    {
        if (hwnd == 0)
        {
            throw new ArgumentException("A window handle is required.", nameof(hwnd));
        }

        if (!_pinned.Add(hwnd))
        {
            _pinned.Remove(hwnd);
            return false;
        }

        return true;
    }

    public void Remember(nint hwnd, bool pinned)
    {
        if (hwnd == 0)
        {
            return;
        }

        if (pinned)
        {
            _pinned.Add(hwnd);
        }
        else
        {
            _pinned.Remove(hwnd);
        }
    }

    public IReadOnlyList<nint> TakeAllForRestore()
    {
        var copy = _pinned.ToList();
        _pinned.Clear();
        return copy;
    }
}
