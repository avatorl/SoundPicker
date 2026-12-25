// The bar that appears on the screen while the volume keys or headphone buttons are used: the icon of the
// device in use, the volume as a line, and the percentage. When the microphone was turned off or on, it
// becomes a small square with only a microphone icon. It disappears by itself.

using System.Drawing.Drawing2D;

namespace SoundPicker;

public class VolumeBar : Form
{
    const double FullOpacity = 0.96;
    const int ShowTime = 1500, FadeStep = 30; // milliseconds
    readonly System.Windows.Forms.Timer _timer = new(); // runs only while the bar is visible
    MenuColors _colors = new(false);
    Icon? _icon;
    IconLook _iconLook;
    int _percent;
    bool _muted;
    bool _iconOnly; // the microphone has no volume line, only its icon in a small square

    public VolumeBar()
    {
        Text = "Sound Picker volume";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None; // sizes are worked out below each time it appears
        DoubleBuffered = true;
        Opacity = FullOpacity;
        _timer.Tick += (_, _) => Fade();
    }

    // The bar must never get in the way: it doesn't take the keyboard away from the program in use,
    // clicks go through it, it stays on top, and it isn't listed in Alt+Tab.
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            const int topMost = 0x8, clickThrough = 0x20, notInAltTab = 0x80, neverActive = 0x08000000;
            var settings = base.CreateParams;
            settings.ExStyle |= topMost | clickThrough | notInAltTab | neverActive;
            return settings;
        }
    }

    int Px(int value) => LogicalToDeviceUnits(value);

    // Shows the bar, or updates it if it is already visible, and starts the waiting time again.
    // At volume 0 it shows "off" and a crossed-out icon, because nothing can be heard. "both" means that it
    // is the volume of two devices.
    public void ShowVolume(DeviceKind kind, int percent, bool muted, bool both = false)
    {
        (_percent, _muted) = (percent, muted);
        // The same icon as near the clock, only larger.
        Appear(new IconLook(kind, IconStatus.InUse, Px(32), muted || percent == 0, false, (int)Math.Round(percent / 10f), both), false);
    }

    // Shows whether the microphone is off or on now. When off, the icon is crossed out and has the
    // red ring that the icon near the clock gets too.
    public void ShowMicrophone(bool off) =>
        Appear(new IconLook(DeviceKind.Microphone, IconStatus.InUse, Px(32), off, off), true);

    // Shows the window with this icon, or updates it if it is already visible. Volume and microphone share
    // one window, so they can never cover each other.
    void Appear(IconLook look, bool iconOnly)
    {
        // Placed again also when it changes between the wide bar and the small square.
        if (!Visible || iconOnly != _iconOnly)
        {
            _iconOnly = iconOnly;
            _colors = new MenuColors(Theme.WindowsIsLight);
            BackColor = _colors.Back;
            Place(Screen.PrimaryScreen?.Bounds ?? Screen.AllScreens[0].Bounds);
        }
        // Redrawn only when it looks different.
        look = look with { Size = Px(32) }; // the bar may just have moved to a screen with another scaling
        if (_icon == null || look != _iconLook)
        {
            _icon?.Dispose();
            (_icon, _iconLook) = (Theme.CreateIcon(look), look);
        }
        Opacity = FullOpacity;
        _timer.Stop();
        _timer.Interval = ShowTime;
        _timer.Start();
        Invalidate();
        if (!Visible) Show();
        Update(); // draws at once, also while a key is held down
    }

    // Centres the bar on the main screen, one fifth of the screen height above the bottom.
    void Place(Rectangle screen)
    {
        Location = screen.Location; // first onto that screen, so that its scaling is used below
        var size = new Size(Px(_iconOnly ? 56 : 340), Px(56));
        Bounds = new Rectangle(new Point(screen.Left + (screen.Width - size.Width) / 2,
            screen.Bottom - screen.Height / 5 - size.Height), size);
        // Asks Windows 11 for rounded corners (setting 33, value 2); older versions ignore this.
        var round = 2;
        Native.DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
    }

    // After the waiting time, makes the bar more transparent in quick steps and then hides it.
    void Fade()
    {
        _timer.Interval = FadeStep;
        if (Opacity > 0.2) { Opacity -= 0.16; return; }
        _timer.Stop();
        Hide();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var middle = Height / 2f;
        if (_icon != null)
        {
            var left = _iconOnly ? (Width - _icon.Width) / 2 : Px(14);
            g.DrawIconUnstretched(_icon, new Rectangle(left, (Height - _icon.Height) / 2, _icon.Width, _icon.Height));
        }
        if (_iconOnly) return;

        // The filled part has the accent colour of Windows, or grey when muted, like the sliders in the menu.
        float start = Px(64), end = Width - Px(72);
        using var rest = new Pen(_colors.Line, Px(6)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var filled = new Pen(_muted ? _colors.Faint : _colors.Accent, Px(6)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(rest, start, middle, end, middle);
        if (_percent > 0) g.DrawLine(filled, start, middle, start + (end - start) * _percent / 100f, middle);

        using var font = new Font("Segoe UI Semibold", Px(_muted ? 14 : 18), GraphicsUnit.Pixel);
        TextRenderer.DrawText(g, _muted ? "muted" : _percent == 0 ? "off" : $"{_percent}%", font, new Rectangle(Width - Px(64), 0, Px(58), Height), _colors.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _icon?.Dispose();
        }
        base.Dispose(disposing);
    }
}
