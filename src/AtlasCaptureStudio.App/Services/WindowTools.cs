using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AtlasCaptureStudio.Services;

public sealed record WindowEntry(nint Handle, string Title);

public static class WindowTools
{
    public const int HotkeyId = 0x4154;
    public const int WmHotkey = 0x0312;
    public const int WmClipboardUpdate = 0x031D;

    public static IReadOnlyList<WindowEntry> ListOpenWindows()
    {
        var ours = (uint)Environment.ProcessId;
        var found = new List<WindowEntry>();
        unsafe
        {
            PInvoke.EnumWindows((hwnd, _) =>
            {
                if (!PInvoke.IsWindowVisible(hwnd))
                {
                    return true;
                }

                var length = PInvoke.GetWindowTextLength(hwnd);
                if (length <= 0)
                {
                    return true;
                }

                Span<char> buffer = stackalloc char[length + 1];
                string title;
                fixed (char* text = buffer)
                {
                    var written = PInvoke.GetWindowText(hwnd, text, buffer.Length);
                    title = written <= 0 ? "" : new string(buffer[..written]).Trim();
                }

                if (title.Length == 0)
                {
                    return true;
                }

                uint pid;
                PInvoke.GetWindowThreadProcessId(hwnd, &pid);
                if (pid == ours)
                {
                    return true;
                }

                found.Add(new WindowEntry((nint)hwnd.Value, title));
                return true;
            }, default);
        }

        return found
            .GroupBy(entry => entry.Handle)
            .Select(group => group.First())
            .OrderBy(entry => entry.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static void SetTopmost(nint hwnd, bool topmost)
    {
        var insert = new HWND(topmost ? -1 : -2);
        var flags = SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE;
        if (!PInvoke.SetWindowPos(new HWND(hwnd), insert, 0, 0, 0, 0, flags))
        {
            throw new InvalidOperationException("Windows rejected the always-on-top change.");
        }
    }

    public static unsafe nint Foreground() => (nint)PInvoke.GetForegroundWindow().Value;

    public static unsafe void Focus(nint hwnd)
    {
        var handle = new HWND(hwnd);
        if (PInvoke.IsIconic(handle))
        {
            PInvoke.ShowWindow(handle, SHOW_WINDOW_CMD.SW_RESTORE);
        }

        var foreground = PInvoke.GetForegroundWindow();
        uint ignoredForeground;
        uint ignoredTarget;
        var foregroundThread = PInvoke.GetWindowThreadProcessId(foreground, &ignoredForeground);
        var targetThread = PInvoke.GetWindowThreadProcessId(handle, &ignoredTarget);
        var current = PInvoke.GetCurrentThreadId();
        var attachedForeground = false;
        var attachedTarget = false;
        try
        {
            if (foregroundThread != 0 && foregroundThread != current)
            {
                attachedForeground = PInvoke.AttachThreadInput(current, foregroundThread, true);
            }

            if (targetThread != 0 && targetThread != current)
            {
                attachedTarget = PInvoke.AttachThreadInput(current, targetThread, true);
            }

            PInvoke.SetForegroundWindow(handle);
        }
        finally
        {
            if (attachedForeground)
            {
                PInvoke.AttachThreadInput(current, foregroundThread, false);
            }

            if (attachedTarget)
            {
                PInvoke.AttachThreadInput(current, targetThread, false);
            }
        }
    }

    public static bool RegisterQuickPin(nint hwnd) =>
        PInvoke.RegisterHotKey(new HWND(hwnd), HotkeyId, HOT_KEY_MODIFIERS.MOD_CONTROL | HOT_KEY_MODIFIERS.MOD_SHIFT, (uint)VIRTUAL_KEY.VK_A);

    public static void UnregisterQuickPin(nint hwnd) => PInvoke.UnregisterHotKey(new HWND(hwnd), HotkeyId);

    public static void WatchClipboard(nint hwnd, bool enable)
    {
        var handle = new HWND(hwnd);
        if (enable)
        {
            PInvoke.AddClipboardFormatListener(handle);
        }
        else
        {
            PInvoke.RemoveClipboardFormatListener(handle);
        }
    }

    public static void PasteForeground()
    {
        var inputs = new INPUT[4];
        inputs[0] = Key(VIRTUAL_KEY.VK_CONTROL, up: false);
        inputs[1] = Key(VIRTUAL_KEY.VK_V, up: false);
        inputs[2] = Key(VIRTUAL_KEY.VK_V, up: true);
        inputs[3] = Key(VIRTUAL_KEY.VK_CONTROL, up: true);
        unsafe
        {
            fixed (INPUT* first = inputs)
            {
                PInvoke.SendInput((uint)inputs.Length, first, sizeof(INPUT));
            }
        }
    }

    public static void ScrollWindow(nint hwnd)
    {
        Focus(hwnd);
        var inputs = new INPUT[1];
        inputs[0].type = INPUT_TYPE.INPUT_MOUSE;
        unsafe
        {
            inputs[0].Anonymous.mi.dwFlags = MOUSE_EVENT_FLAGS.MOUSEEVENTF_WHEEL;
            inputs[0].Anonymous.mi.mouseData = unchecked((uint)(-120 * 3));
            fixed (INPUT* first = inputs)
            {
                PInvoke.SendInput(1, first, sizeof(INPUT));
            }
        }
    }

    private static INPUT Key(VIRTUAL_KEY key, bool up)
    {
        var input = new INPUT { type = INPUT_TYPE.INPUT_KEYBOARD };
        unsafe
        {
            input.Anonymous.ki.wVk = key;
            input.Anonymous.ki.dwFlags = up ? KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP : 0;
        }

        return input;
    }
}
