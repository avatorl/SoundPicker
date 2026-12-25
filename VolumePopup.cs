// Keeps the volume popup of Windows, or the microphone popup of Lenovo laptops, out of sight while
// Sound Picker shows its own bar instead. There is no official setting for this, so the popup's window
// is found by its type (and size), and made fully transparent for a few seconds. If an update changes
// the popup, it simply becomes visible again.

using System.Runtime.InteropServices;

namespace SoundPicker;

public class VolumePopup : IDisposable
{
    // The popup stays for 2 to 3 seconds after the last change. It is put back after that, because
    // the same window is used for other messages, such as the screen brightness.
    const int HiddenTime = 3000, CheckAgain = 500;
    const int ExtraStyle = -20, CanBeTransparent = 0x80000, UseOpacity = 2;
    readonly Lock _gate = new();
    readonly System.Threading.Timer _putBack;
    readonly bool _lenovo;
    bool _closed;

    // Handles the popup of Lenovo's hotkey program if "lenovo" is true, otherwise the one of Windows.
    public VolumePopup(bool lenovo = false)
    {
        _lenovo = lenovo;
        _putBack = new(_ => PutBack(false));
        PutBack(true); // in case an earlier copy was ended while the popup was transparent
    }

    // Makes the popup transparent for now. Called on one of Windows' own threads as soon as a headphone
    // button or a change of the microphone is reported, because the popup appears only a few milliseconds
    // later. The work is done on another thread, so that a busy program can never hold up the sound system.
    public void HideForNow() => ThreadPool.QueueUserWorkItem(_ =>
    {
        lock (_gate)
        {
            if (_closed) return;
            foreach (var window in Find())
            {
                // Doing it again would make a hidden Lenovo popup flash.
                if (IsHidden(window)) continue;
                var style = GetWindowLong(window, ExtraStyle);
                // Lenovo's popup manages its own transparency. Windows accepts ours only after this
                // style has been switched off and on.
                if (_lenovo) SetWindowLong(window, ExtraStyle, style & ~CanBeTransparent);
                SetWindowLong(window, ExtraStyle, style | CanBeTransparent);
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
                if (_lenovo ? !IsHidden(window) : (style & CanBeTransparent) == 0) continue;
                if (!now && IsWindowVisible(window))
                {
                    _putBack.Change(CheckAgain, Timeout.Infinite);
                    return;
                }
                if (!_lenovo) SetLayeredWindowAttributes(window, 0, 255, UseOpacity);
                SetWindowLong(window, ExtraStyle, style & ~CanBeTransparent);
                // Lenovo's popup needs the style back to set its own transparency again.
                if (_lenovo) SetWindowLong(window, ExtraStyle, style);
            }
        }
    }

    // Whether this PC has the popup right now.
    public bool Exists => Find().Count > 0;

    // Whether this program made the popup fully transparent.
    static bool IsHidden(IntPtr window) =>
        GetLayeredWindowAttributes(window, out _, out var opacity, out var used) && (used & UseOpacity) != 0 && opacity == 0;

    // Finds the popup, which exists all the time but is mostly hidden. On other laptops there is no Lenovo
    // popup, and then nothing is found. Windows Explorer uses the same type of window for larger things,
    // such as Alt+Tab, so for that one the size counts too.
    List<IntPtr> Find()
    {
        var found = new List<IntPtr>();
        if (_lenovo)
        {
            var popup = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "{11AD28A8-838B-4781-BCA9-4CE43C38818F}", null);
            if (popup != IntPtr.Zero) found.Add(popup);
            return found;
        }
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
    [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr window, out uint colour, out byte opacity, out uint what);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr window, uint colour, byte opacity, uint what);
}
