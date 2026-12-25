// The volume slider shown under each heading in the menu, for the device in use. While two devices play the
// same sound, it changes both, and each of them has its own slider below its name.
// Drag it, click on it, turn the mouse wheel or use the arrow keys. Click the symbol to mute.

using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace SoundPicker;

// The slider itself: a mute symbol, a bar with a round handle, and the percentage.
class VolumeSlider : Control
{
    readonly IVolume _device;
    readonly MenuColors _colors;
    readonly bool _microphone;
    readonly System.Windows.Forms.Timer _refresh = new() { Interval = 300 };
    int _percent;
    bool _muted;
    int _wheel; // wheel movement not yet used; fine-grained wheels send small amounts

    // Whether the user is moving the handle right now.
    public bool IsDragging { get; private set; }

    // "name" is the device, if the slider belongs to one of two; screen readers say it.
    public VolumeSlider(IVolume device, Flow flow, MenuColors colors, string? name = null)
    {
        _device = device;
        _colors = colors;
        _microphone = flow == Flow.Input;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = colors.Back;
        AccessibleRole = AccessibleRole.Slider;
        AccessibleName = name != null ? $"Volume of {name}" : _microphone ? "Microphone volume" : "Sound volume";
        _percent = device.Percent;
        _muted = device.Muted;
        // Follows changes made elsewhere, such as with the volume keys, while the menu is open.
        _refresh.Tick += (_, _) => { if (Visible && !IsDragging) Try(ReadDevice); };
        _refresh.Start();
    }

    // Sizes are given for a normal screen and enlarged on high-resolution ones.
    int Px(int value) => LogicalToDeviceUnits(value);
    int BarLeft => Px(44);
    int BarRight => Width - Px(58);

    // The device can disappear while the menu is open; the slider then simply stops working.
    void Try(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            _refresh.Stop();
            Enabled = false;
            Log.Write($"Volume is no longer available: {e.Message}");
        }
    }

    void ReadDevice()
    {
        var (percent, muted) = (_device.Percent, _device.Muted);
        if (percent == _percent && muted == _muted) return;
        (_percent, _muted) = (percent, muted);
        Invalidate();
    }

    // Changing the volume also ends muting, as in Windows itself.
    void SetVolume(int percent) => Try(() =>
    {
        percent = Math.Clamp(percent, 0, 100);
        if (percent != _percent) _device.Percent = _percent = percent;
        if (_muted) _device.Muted = _muted = false;
        Invalidate();
    });

    void SetFromMouse(int x) => SetVolume((int)Math.Round((x - BarLeft) * 100.0 / Math.Max(1, BarRight - BarLeft)));

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (e.X < BarLeft - Px(8)) Try(() => { _device.Muted = _muted = !_muted; Invalidate(); });
        else
        {
            IsDragging = true;
            SetFromMouse(e.X);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsDragging) SetFromMouse(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        IsDragging = false;
    }

    // One notch of the wheel (120 units) changes the volume by 2, as in Windows.
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        _wheel += e.Delta;
        var steps = _wheel / 120;
        _wheel -= steps * 120;
        if (steps != 0) SetVolume(_percent + steps * 2);
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
    }

    // Left and right change the volume; other keys keep moving through the menu.
    protected override bool ProcessCmdKey(ref Message message, Keys key)
    {
        if (key is not (Keys.Left or Keys.Right)) return base.ProcessCmdKey(ref message, key);
        SetVolume(_percent + (key == Keys.Right ? 2 : -2));
        return true;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        _colors.FillBack(g, ClientRectangle);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var middle = Height / 2f;

        // Symbols from the Windows icon font: microphone or speaker, crossed out when muted.
        var symbol = (_microphone, _muted) switch
        {
            (true, false) => "\uE720",
            (true, true) => "\uF781",
            (false, false) => "\uE767",
            _ => "\uE74F"
        };
        using var symbolFont = new Font("Segoe MDL2 Assets", Px(16), GraphicsUnit.Pixel);
        const TextFormatFlags centered = TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding;
        _colors.DrawText(g, symbol, symbolFont, new Rectangle(Px(6), 0, Px(26), Height), _colors.Text, centered);

        // The part up to the handle has the accent colour of Windows, or grey when muted.
        var handle = BarLeft + (BarRight - BarLeft) * _percent / 100f;
        using var rest = new Pen(_colors.Line, Px(4)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var filled = new Pen(_muted ? _colors.Faint : _colors.Accent, Px(4)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(rest, BarLeft, middle, BarRight, middle);
        if (_percent > 0) g.DrawLine(filled, BarLeft, middle, handle, middle);
        float radius = Px(Focused ? 9 : 8);
        using var knob = new SolidBrush(filled.Color);
        g.FillEllipse(knob, handle - radius, middle - radius, radius * 2, radius * 2);
        g.FillEllipse(Brushes.White, handle - radius / 2, middle - radius / 2, radius, radius);

        _colors.DrawText(g, _muted ? "muted" : $"{_percent}%", Font,
            new Rectangle(Width - Px(50), 0, Px(48), Height), _colors.Faint, centered);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _refresh.Dispose();
            _device.Dispose();
        }
        base.Dispose(disposing);
    }
}

// Places a slider, the buttons of the amplifier or a message in the menu and lets it take the full width.
class WideItem : ToolStripControlHost
{
    public WideItem(Control slider) : base(slider)
    {
        AutoSize = false;
        Size = new Size(slider.LogicalToDeviceUnits(340), slider is MenuNote ? slider.Height : slider.LogicalToDeviceUnits(34));
        Margin = Padding.Empty;
        Padding = Padding.Empty;
    }
}
