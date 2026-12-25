// The equalizer window: ten sliders that make low, middle and high tones of one device louder or softer.
// Changes are heard and saved at once. An engine inside Windows does the work; see EqualizerApo.cs.

using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace SoundPicker;

// One upright slider with the change above it and the tone below it, in the style of the volume slider. Drag it, click
// on it, turn the mouse wheel or use the arrow keys. A double-click sets it to 0.
class BandSlider : Control
{
    readonly MenuColors _colors;
    readonly string _tone;
    int _change, _wheel; // the change in dB; wheel movement not yet used
    bool _dragging;

    public event Action? Changed;

    public BandSlider(int hertz, int change, MenuColors colors)
    {
        (_colors, _change) = (colors, change);
        _tone = hertz < 1000 ? $"{hertz}" : $"{hertz / 1000}k";
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        AccessibleRole = AccessibleRole.Slider;
        Describe();
    }

    // The attribute only tells the visual designer of .NET, which isn't used here, to leave this alone.
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Change
    {
        get => _change;
        set
        {
            value = Math.Clamp(value, -EqualizerApo.MostChange, EqualizerApo.MostChange);
            if (value == _change) return;
            _change = value;
            Describe();
            Invalidate();
            Changed?.Invoke();
        }
    }

    // What screen readers say.
    void Describe() => AccessibleName = $"{_tone} hertz: {_change} decibels";

    int Px(int value) => LogicalToDeviceUnits(value);
    int Top0 => Px(36);
    int Bottom0 => Height - Px(36);

    void SetFromMouse(int y) =>
        Change = (int)Math.Round(EqualizerApo.MostChange - (y - Top0) * 2.0 * EqualizerApo.MostChange / Math.Max(1, Bottom0 - Top0));

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        if (e.Clicks == 2) { Change = 0; return; }
        _dragging = true;
        SetFromMouse(e.Y);
    }

    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (_dragging) SetFromMouse(e.Y); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _dragging = false; }

    // One notch of the wheel (120 units) is 1 dB.
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        _wheel += e.Delta;
        Change += _wheel / 120;
        _wheel %= 120;
    }

    // Up and down change this band; left, right and Tab go to another one.
    protected override bool ProcessCmdKey(ref Message message, Keys key)
    {
        if (key is not (Keys.Up or Keys.Down)) return base.ProcessCmdKey(ref message, key);
        Change += key == Keys.Up ? 1 : -1;
        return true;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(_colors.Glass ? Color.Transparent : _colors.Back);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float middle = Width / 2f, zero = (Top0 + Bottom0) / 2f, handle = zero - _change * (Bottom0 - Top0) / (2f * EqualizerApo.MostChange);

        // The bar, with a short line at 0 and the part from there to the handle in the accent colour.
        using var rest = new Pen(_colors.Line, Px(4)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var filled = new Pen(_colors.Accent, Px(4)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var mark = new Pen(_colors.Line, Px(1));
        g.DrawLine(rest, middle, Top0, middle, Bottom0);
        g.DrawLine(mark, middle - Px(12), zero, middle + Px(12), zero);
        if (_change != 0) g.DrawLine(filled, middle, zero, middle, handle);
        float radius = Px(Focused ? 9 : 8);
        using var knob = new SolidBrush(_colors.Accent);
        g.FillEllipse(knob, middle - radius, handle - radius, radius * 2, radius * 2);
        g.FillEllipse(Brushes.White, middle - radius / 2, handle - radius / 2, radius, radius);

        const TextFormatFlags centered = TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding;
        _colors.DrawText(g, _change > 0 ? $"+{_change}" : $"{_change}", Font, new Rectangle(0, 0, Width, Px(24)), _colors.Text, centered);
        _colors.DrawText(g, _tone, Font, new Rectangle(0, Height - Px(24), Width, Px(24)), _colors.Faint, centered);
    }
}

public class EqualizerWindow : Form
{
    readonly string _id;
    readonly MenuColors _colors = new(!Application.IsDarkModeEnabled, Application.IsDarkModeEnabled && Theme.GlassIsPossible); // as in the settings window
    readonly List<BandSlider> _sliders = [];
    readonly Label _problem = new() { UseMnemonic = false }; // beside the button; empty unless saving failed
    readonly Button _reset = new() { Text = "Set all to 0", AutoSize = true };
    // While a slider is dragged, changes are saved a few times a second instead of at every small step.
    readonly System.Windows.Forms.Timer _save = new() { Interval = 200 };

    public EqualizerWindow(AudioDevice device)
    {
        _id = device.Id;
        Text = $"Equalizer - {device.Name}";
        Font = new Font("Segoe UI", 10f);
        // Everything is placed by this window itself, so .NET must not change sizes as well.
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        Icon = Theme.CreateIcon(new(device.Kind, IconStatus.InUse, 32));
        HandleCreated += (_, _) => Theme.UseWindowBackground(this, _colors);

        var tuning = EqualizerApo.Read(_id);
        for (var i = 0; i < EqualizerApo.Bands.Length; i++)
        {
            var slider = new BandSlider(EqualizerApo.Bands[i], tuning.Bands[i], _colors);
            slider.Changed += _save.Start;
            _sliders.Add(slider);
            Controls.Add(slider);
        }
        _reset.Click += (_, _) => _sliders.ForEach(s => s.Change = 0);
        Controls.Add(_reset);
        Controls.Add(_problem);
        Arrange();

        _save.Tick += (_, _) => Save();
        FormClosing += (_, _) => { if (_save.Enabled) Save(); }; // the last change counts even if the window is closed at once
        var (icon, font) = (Icon, Font);
        Disposed += (_, _) => { _save.Dispose(); icon.Dispose(); font.Dispose(); };
    }

    // Gives everything its place. Only the scaling of the screen matters, so moving a slider never changes a size.
    void Arrange()
    {
        int Px(int value) => LogicalToDeviceUnits(value);
        ClientSize = new Size(Px(620), Px(306));
        for (var i = 0; i < _sliders.Count; i++) _sliders[i].Bounds = new Rectangle(Px(10 + i * 60), Px(10), Px(60), Px(240));
        _reset.Location = new Point(Px(14), Px(260));
        _problem.Bounds = new Rectangle(Px(125), Px(256), Px(485), Px(44));
    }

    // The window was moved to a screen with another scaling.
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        Arrange();
    }

    // Passes the positions of the sliders on to the engine. The amplifier is read again each time, because
    // it can be changed in the menu while this window is open.
    void Save()
    {
        _save.Stop();
        try
        {
            var tuning = EqualizerApo.Read(_id);
            for (var i = 0; i < _sliders.Count; i++) tuning.Bands[i] = _sliders[i].Change;
            EqualizerApo.Save(_id, tuning);
            _problem.Text = "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"Could not save the equalizer: {e}");
            _problem.Text = $"This change could not be saved. Move a slider to try again.\nDetails: {Log.FilePath}";
        }
    }
}
