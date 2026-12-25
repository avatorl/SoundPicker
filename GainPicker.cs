// The amplifier in the menu: a row of buttons for the device in use, from Off to +10 dB. The menu stays open when
// one is clicked, so that the levels can be compared. The left and right arrow keys work too.

using System.Drawing.Drawing2D;

namespace SoundPicker;

class GainPicker : Control
{
    readonly MenuColors _colors;
    readonly Func<int, bool> _choose; // applies a level, and returns whether that worked
    int _gain;
    int _under = -1; // the button under the mouse, or -1

    public GainPicker(int gain, MenuColors colors, Func<int, bool> choose)
    {
        (_gain, _colors, _choose) = (gain, colors, choose);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = colors.Back;
        AccessibleRole = AccessibleRole.Slider;
        Describe();
    }

    int Px(int value) => LogicalToDeviceUnits(value);

    static string TextOf(int gain) => gain == 0 ? "Off" : $"+{gain}";

    // What screen readers say.
    void Describe() => AccessibleName = _gain == 0 ? "Amplifier: off" : $"Amplifier: {_gain} decibels louder";

    // The place of one button. They share the space to the right of the word "Amplifier".
    Rectangle PlaceOf(int number)
    {
        int left = Px(100), width = (Width - left - Px(34)) / EqualizerApo.Gains.Length;
        return new Rectangle(left + number * width, Px(4), width - Px(4), Height - Px(8));
    }

    int ButtonAt(Point point) => Array.FindIndex([.. Enumerable.Range(0, EqualizerApo.Gains.Length)], i => PlaceOf(i).Contains(point));

    void Choose(int number)
    {
        if (number < 0 || number >= EqualizerApo.Gains.Length || EqualizerApo.Gains[number] == _gain) return;
        if (!_choose(EqualizerApo.Gains[number])) return;
        _gain = EqualizerApo.Gains[number];
        Describe();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) Choose(ButtonAt(e.Location));
    }

    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); LightUp(ButtonAt(e.Location)); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); LightUp(-1); }

    void LightUp(int number)
    {
        if (number == _under) return;
        _under = number;
        Invalidate();
    }

    // Left and right choose the next level; other keys keep moving through the menu.
    protected override bool ProcessCmdKey(ref Message message, Keys key)
    {
        if (key is not (Keys.Left or Keys.Right)) return base.ProcessCmdKey(ref message, key);
        Choose(Array.IndexOf(EqualizerApo.Gains, _gain) + (key == Keys.Right ? 1 : -1));
        return true;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        _colors.FillBack(g, ClientRectangle);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        _colors.DrawText(g, "Amplifier", Font, new Rectangle(Px(18), 0, Px(80), Height), _colors.Text, TextFormatFlags.VerticalCenter);
        for (var i = 0; i < EqualizerApo.Gains.Length; i++)
        {
            // The chosen level has a background in the accent colour, like the device in use.
            var (place, chosen) = (PlaceOf(i), EqualizerApo.Gains[i] == _gain);
            using var fill = new SolidBrush(chosen ? Color.FromArgb(_colors.Light ? 60 : 90, _colors.Accent) : i == _under ? _colors.Hover : Color.Transparent);
            Theme.FillRounded(g, fill, place.X, place.Y, place.Width, place.Height, Px(5));
            if (chosen && Focused)
            {
                using var edge = new Pen(_colors.Accent, Px(1));
                using var path = new GraphicsPath();
                path.AddRoundedRectangle(place, new Size(Px(10), Px(10)));
                g.DrawPath(edge, path);
            }
            _colors.DrawText(g, TextOf(EqualizerApo.Gains[i]), Font, place, chosen ? _colors.Text : _colors.Faint,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        }
        _colors.DrawText(g, "dB", Font, new Rectangle(Width - Px(34), 0, Px(30), Height), _colors.Faint, TextFormatFlags.VerticalCenter);
    }
}
