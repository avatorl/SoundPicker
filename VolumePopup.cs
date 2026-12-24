// Keeps the volume popup of Windows out of sight while Sound Picker shows its own bar instead.
// Windows has no official setting for this, so the popup's window is found by its type, size and
// program, and made fully transparent for a few seconds. If a Windows update changes the popup,
// it simply becomes visible again.

using System.Runtime.InteropServices;

namespace SoundPicker;

public class VolumePopup : IDisposable
{
    // The popup stays for a little over 2 seconds after the last change. It is put back after that,
    // because Windows uses the same window for other messages, such as the screen brightness.
    const int HiddenTime = 3000, CheckAgain = 500;
    const int ExtraStyle = -20, CanBeTransparent = 0x80000, UseOpacity = 2;
    readonly Lock _gate = new();
    readonly System.Threading.Timer _putBack;
    bool _closed;

    public VolumePopup()
    {
        _putBack = new(_ => PutBack(false));
        PutBack(true); // in case an earlier copy was ended while the popup was transparent
    }

    // Makes the popup transparent for now. Called on one of Windows' own threads as soon as a headphone
    // button is reported, because the popup appears only a few milliseconds later. The work is done
    // on another thread, so that a busy Windows Explorer can never hold up the sound system.
    public void HideForNow() => ThreadPool.QueueUserWorkItem(_ =>
    {
        lock (_gate)
        {
            if (_closed) return;
            foreach (var window in Find())
            {
                SetWindowLong(window, ExtraStyle, GetWindowLong(window, ExtraStyle) | CanBeTransparent);
                SetLayeredWindowAttributes(window, 0, 0, UseOpacity);
            }
            _putBack.Change(HiddenTime, Timeout.Infinite);
        }
    });

    // Makes the popup normal again, once it has disappeared by itself or at once if "now" is true.
    void PutBack(bool now)
    {
        lock (_gate)
        {
            if (_closed) return;
            foreach (var window in Find())
            {
                var style = GetWindowLong(window, ExtraStyle);
                if ((style & CanBeTransparent) == 0) continue;
                if (!now && IsWindowVisible(window))
                {
                    _putBack.Change(CheckAgain, Timeout.Infinite);
                    return;
                }
                SetLayeredWindowAttributes(window, 0, 255, UseOpacity);
                SetWindowLong(window, ExtraStyle, style & ~CanBeTransparent);
            }
        }
    }

    // Finds the popup, which exists all the time but is mostly hidden. Windows Explorer uses the same
    // type of window for larger things, such as Alt+Tab, so the size counts too.
    static List<IntPtr> Find()
    {
        var found = new List<IntPtr>();
        // Explorer owns the desktop, so its program number is found through that.
        GetWindowThreadProcessId(GetShellWindow(), out var explorer);
        for (var window = IntPtr.Zero; (window = FindWindowEx(IntPtr.Zero, window, "XamlExplorerHostIslandWindow", null)) != IntPtr.Zero;)
        {
            GetWindowThreadProcessId(window, out var program);
            if (program != explorer || !GetWindowRect(window, out var place)) continue;
            var scale = GetDpiForWindow(window) / 96f;
            if (place.Right - place.Left < 400 * scale && place.Bottom - place.Top < 100 * scale) found.Add(window);
        }
        return found;
    }

    public void Dispose()
    {
        PutBack(true);
        lock (_gate) _closed = true;
        _putBack.Dispose();
    }

    struct Place { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint program);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string type, string? title);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Place place);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int what);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr window, int what, int value);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr window, uint colour, byte opacity, uint what);
}
