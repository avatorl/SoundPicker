// The appearance of the menu and tray icon, following the Windows light or dark theme.

using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace SoundPicker;

// What the colour of the tray icon tells: a device is in use, a chosen one is being
// connected, a chosen one didn't answer, or there is no sound device at all.
public enum IconStatus { InUse, Connecting, NoAnswer, NoDevice }

// Everything the tray icon shows. VolumeStep is 0 (silent) to 10 (full); Size is in pixels.
// TwoDevices replaces the shape of the device by a 2.
public readonly record struct IconLook(DeviceKind Kind, IconStatus Status, int Size,
    bool SoundOff = false, bool MicrophoneOff = false, int VolumeStep = 10, bool TwoDevices = false);

// Light or dark: the same as Windows, or always one of them.
public enum Look { SameAsWindows, Light, Dark }

public static class Theme
{
    // Windows has two separate choices of light or dark: one for apps, and one for Windows itself (the taskbar and
    // what opens from it). Everything in this program follows the second one, unless the user chose light or dark
    // in the settings window.
    public static Look Choice { get; set; }
    public static bool IsLight => Choice switch
    {
        Look.Light => true,
        Look.Dark => false,
        _ => IsOn("SystemUsesLightTheme", false)
    };

    // Whether the menu and the settings window can be made of glass: transparency effects are switched on in Windows (Settings >
    // Personalization > Colors), and this is Windows 11 22H2 or later. Otherwise they are solid.
    public static bool GlassIsPossible => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621) && IsOn("EnableTransparency", true);

    // Makes a window see-through like the menu, or solid grey if that isn't possible. See-through works only in dark
    // mode: Windows draws lists and boxes as if on a solid window, and on glass only light text stays visible.
    // Black then means "nothing here", so that the glass behind it can be seen.
    internal static void UseWindowBackground(Form window, MenuColors colors)
    {
        // Gives the title bar the same grey (setting 35); older versions of Windows ignore this.
        var grey = ColorTranslator.ToWin32(colors.Back);
        Native.DwmSetWindowAttribute(window.Handle, 35, ref grey, sizeof(int));

        var glass = !colors.Light && GlassIsPossible;
        window.BackColor = glass ? Color.Black : colors.Back;
        // On a dark window the text is light grey, because white is too bright for this much text. On glass a darker
        // grey is used, because Windows adds the brightness of the glass to it; the result looks the same.
        window.ForeColor = colors.Light ? colors.Text : MenuColors.Grey(glass ? 165 : 205);

        // Asks Windows for the glass behind the window, or for none.
        var tint = colors.Tint;
        var fill = new WindowFill { State = glass ? 4 : 0, Tint = (uint)(tint.A << 24 | tint.B << 16 | tint.G << 8 | tint.R) };
        var size = Marshal.SizeOf<WindowFill>();
        var place = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(fill, place, false);
            var change = new WindowChange { Setting = 19, Value = place, Size = size };
            Native.SetWindowCompositionAttribute(window.Handle, ref change);
        }
        finally { Marshal.FreeHGlobal(place); }
    }

    // Reads one of the user's choices about colours. "otherwise" counts if Windows has not stored it.
    static bool IsOn(string choice, bool otherwise)
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue(choice) is int value ? value != 0 : otherwise;
    }

    // The accent colour that the user chose in Windows, in the shade Windows itself uses on a light or dark
    // background. Windows keeps eight shades, four bytes each (red, green, blue, unused), from light to dark.
    public static Color Accent(bool light)
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent");
        if (key?.GetValue("AccentPalette") is not byte[] { Length: >= 32 } shades) return Color.FromArgb(0, 120, 230);
        var start = (light ? 4 : 1) * 4;
        return Color.FromArgb(shades[start], shades[start + 1], shades[start + 2]);
    }

    // The sign for a kind of device in the Windows icon font "Segoe MDL2 Assets".
    public static string Symbol(DeviceKind kind) => kind switch
    {
        DeviceKind.Headphones => "\uE7F6",
        DeviceKind.Screen => "\uE7F4",
        DeviceKind.Microphone => "\uE720",
        _ => "\uE7F5" // loudspeaker
    };

    // Draws the tray icon: a black shape on a round coloured background, which is easy to see on
    // both dark and light taskbars. The shape shows the kind of device, the colour its status.
    // A line across it shows that the sound is off, a red ring around it that the microphone is off.
    // The green gets paler as the volume goes down.
    public static Icon CreateIcon(IconLook look)
    {
        var size = look.Size;
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.ScaleTransform(size / 16f, size / 16f); // everything below is drawn on a 16 x 16 grid

            using var circle = new SolidBrush(look.Status switch
            {
                IconStatus.InUse => Fade(Color.FromArgb(0, 200, 70), look.VolumeStep / 10f), // green
                IconStatus.Connecting => Color.FromArgb(255, 216, 74), // yellow
                IconStatus.NoAnswer => Color.FromArgb(255, 79, 109),   // red
                _ => Color.FromArgb(163, 170, 181)                     // grey
            });
            // The circle fills all the space Windows gives an icon. The ring covers only its outer edge,
            // so the circle and the shape keep their size when the ring appears.
            g.FillEllipse(circle, 0.05f, 0.05f, 15.9f, 15.9f);
            if (look.MicrophoneOff)
            {
                if (look.Status == IconStatus.NoAnswer)
                {
                    // On the red circle, a thin dark line keeps the red ring visible.
                    using var gap = new Pen(Color.Black, 1f);
                    g.DrawEllipse(gap, 2.2f, 2.2f, 11.6f, 11.6f);
                }
                using var ring = new Pen(Color.FromArgb(255, 40, 40), 1.9f);
                g.DrawEllipse(ring, 0.95f, 0.95f, 14.1f, 14.1f);
            }

            // The shapes are made slightly smaller around the middle, to stay inside the circle.
            g.TranslateTransform(8, 8);
            g.ScaleTransform(0.77f, 0.77f);
            g.TranslateTransform(-8, -8);

            // Without any device there is no shape, just the grey circle.
            if (look.Status != IconStatus.NoDevice)
            {
                if (look.TwoDevices) DrawTwo(g);
                else if (look.Kind == DeviceKind.Headphones) DrawHeadphones(g);
                else if (look.Kind == DeviceKind.Screen) DrawScreen(g);
                else if (look.Kind == DeviceKind.Microphone) DrawMicrophone(g);
                else DrawSpeaker(g);
            }

            if (look.SoundOff)
            {
                // A wider line in the background colour keeps the black line apart from the black shape.
                g.ResetTransform();
                g.ScaleTransform(size / 16f, size / 16f);
                using var gap = new Pen(circle, 3.4f);
                using var line = new Pen(Color.Black, 1.6f);
                const float edge = 2.9f;
                g.DrawLine(gap, edge + 0.8f, edge + 0.8f, 15.2f - edge, 15.2f - edge);
                g.DrawLine(line, edge, edge, 16 - edge, 16 - edge);
            }
        }
        // Windows hands out a temporary icon that must be released, so a separate copy is returned.
        var handle = bitmap.GetHicon();
        try { return (Icon)Icon.FromHandle(handle).Clone(); }
        finally { Native.DestroyIcon(handle); }
    }

    // Mixes a colour with light grey: strength 1 leaves it as it is, 0 keeps only a hint of it.
    static Color Fade(Color color, float strength)
    {
        var share = 0.1f + 0.9f * strength;
        int Mix(int part, int grey) => (int)(grey + (part - grey) * share);
        return Color.FromArgb(Mix(color.R, 190), Mix(color.G, 194), Mix(color.B, 200));
    }

    // A large 2, for the same sound on two devices.
    static void DrawTwo(Graphics g)
    {
        using var font = new FontFamily("Segoe UI");
        using var digit = new GraphicsPath();
        digit.AddString("2", font, (int)FontStyle.Bold, 100, PointF.Empty, StringFormat.GenericTypographic);
        // Scaled by its real outline, so that it is exactly in the middle.
        var outline = digit.GetBounds();
        const float height = 13.4f;
        using var fit = new Matrix();
        fit.Translate(8, 8);
        fit.Scale(height / outline.Height, height / outline.Height);
        fit.Translate(-outline.X - outline.Width / 2, -outline.Y - outline.Height / 2);
        digit.Transform(fit);
        g.FillPath(Brushes.Black, digit);
    }

    // A thick band over the head and two solid ear cups.
    static void DrawHeadphones(Graphics g)
    {
        using var band = new Pen(Color.Black, 1.9f);
        g.DrawArc(band, 3.2f, 3, 9.6f, 10.5f, 180, 180);
        FillRounded(g, Brushes.Black, 2.2f, 7.8f, 3.6f, 5.7f, 1.3f);
        FillRounded(g, Brushes.Black, 10.2f, 7.8f, 3.6f, 5.7f, 1.3f);
    }

    // A solid loudspeaker with one sound wave.
    static void DrawSpeaker(Graphics g)
    {
        g.FillPolygon(Brushes.Black, new PointF[] { new(2, 5.8f), new(4.6f, 5.8f), new(8.6f, 2.4f), new(8.6f, 13.6f), new(4.6f, 10.2f), new(2, 10.2f) });
        using var wave = new Pen(Color.Black, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(wave, 6.2f, 3.6f, 7, 8.8f, -52, 104);
    }

    // A TV on a stand.
    static void DrawScreen(Graphics g)
    {
        using var frame = new Pen(Color.Black, 1.7f) { LineJoin = LineJoin.Round };
        g.DrawRectangle(frame, 2.6f, 3.4f, 10.8f, 7);
        g.FillRectangle(Brushes.Black, 5, 12, 6, 1.7f);
    }

    // A microphone in its holder, on a stand. Only VolumeBar.cs uses it, not the tray icon.
    static void DrawMicrophone(Graphics g)
    {
        FillRounded(g, Brushes.Black, 5.7f, 1.4f, 4.6f, 8, 2.2f);
        using var holder = new Pen(Color.Black, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(holder, 3.4f, 2.9f, 9.2f, 9, 0, 180);
        g.DrawLine(holder, 8, 12, 8, 14.2f);
        g.DrawLine(holder, 5.4f, 14.4f, 10.6f, 14.4f);
    }

    public static void FillRounded(Graphics g, Brush brush, float x, float y, float width, float height, float radius)
    {
        using var path = new GraphicsPath();
        path.AddRoundedRectangle(new RectangleF(x, y, width, height), new SizeF(radius * 2, radius * 2));
        g.FillPath(brush, path);
    }
}

// The colours of the menu, its sliders and the volume bar: grey, like the taskbar. With "glass", the grey is only a
// tint, through which a blurred picture of what is behind the menu can be seen.
class MenuColors(bool light, bool glass = false)
{
    public bool Light => light;
    public bool Glass => glass;
    public Color Back { get; } = light ? Grey(243) : Grey(32);
    public Color Tint { get; } = light ? Color.FromArgb(200, Grey(243)) : Color.FromArgb(215, Grey(36)); // the first number: how strong
    public Color Hover { get; } = light ? Color.FromArgb(20, 0, 0, 0) : Color.FromArgb(24, 255, 255, 255);
    public Color Line { get; } = light ? Grey(glass ? 185 : 215) : Grey(glass ? 100 : 75);
    public Color Text { get; } = light ? Grey(27) : Color.White;
    public Color Faint { get; } = light ? Grey(glass ? 75 : 96) : Grey(glass ? 205 : 175);
    public Color Accent { get; } = Theme.Accent(light);
    public Color On { get; } = light ? Color.FromArgb(0, 125, 55) : Color.FromArgb(95, 215, 125); // green, for the status of the devices in use

    // A grey from 0 (black) to 255 (white).
    public static Color Grey(int brightness) => Color.FromArgb(brightness, brightness, brightness);

    // Fills the background of the menu or of a slider in it.
    public void FillBack(Graphics g, Rectangle area)
    {
        if (!glass) { using var solid = new SolidBrush(Back); g.FillRectangle(solid, area); return; }
        g.Clear(Color.Transparent); // removes what was drawn before
        using var tint = new SolidBrush(Tint);
        g.FillRectangle(tint, area);
    }

    // Writes text. The usual way gives the sharpest letters but makes holes in glass, so there another way is used.
    public void DrawText(Graphics g, string? text, Font font, Rectangle area, Color color, TextFormatFlags flags)
    {
        if (!glass) { TextRenderer.DrawText(g, text, font, area, color, flags); return; }
        // The usual way leaves a little room beside the text; the same is done here, so that everything stays aligned.
        if (!flags.HasFlag(TextFormatFlags.NoPadding)) area.Inflate(-font.Height / 5, 0);
        using var format = new StringFormat(StringFormat.GenericTypographic)
        {
            Alignment = flags.HasFlag(TextFormatFlags.HorizontalCenter) ? StringAlignment.Center
                : flags.HasFlag(TextFormatFlags.Right) ? StringAlignment.Far : StringAlignment.Near,
            LineAlignment = flags.HasFlag(TextFormatFlags.VerticalCenter) ? StringAlignment.Center : StringAlignment.Near,
            HotkeyPrefix = HotkeyPrefix.Hide // turns the doubled "&" of device names into one
        };
        format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush, area, format);
    }
}

// A line of the menu for one device, with the icon of its kind. "Checked" means that the device is in use.
class DeviceItem(string text, DeviceKind kind) : ToolStripMenuItem(text)
{
    public DeviceKind Kind => kind;

    // The notes on the right, such as "connected" and "Eq", and whether each one is green while the device is in use.
    public IReadOnlyList<(string Text, bool Green)> Notes { get; private set; } = [];

    public void Show(IReadOnlyList<(string Text, bool Green)> notes)
    {
        Notes = notes;
        ShortcutKeyDisplayString = Join(notes); // makes Windows Forms reserve the room for them
        Invalidate();
    }

    // The spaces are slightly wider than the gaps in the picture, where the notes are placed one by one.
    public static string Join(IEnumerable<(string Text, bool Green)> notes) => string.Join("   ", notes.Select(n => n.Text));
}

// A message at the top of the menu. It is spread over several lines, so that a long one doesn't make the menu wider.
class MenuNote : Control
{
    readonly MenuColors _colors;

    public MenuNote(string text, Font font, MenuColors colors)
    {
        (_colors, Font, Text, BackColor) = (colors, font, text, colors.Back);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        AccessibleRole = AccessibleRole.StaticText;
        AccessibleName = text;
        // The height follows from the text, which is measured in the same way as it is drawn.
        var width = LogicalToDeviceUnits(340);
        using var g = CreateGraphics();
        Size = new Size(width, (int)Math.Ceiling(g.MeasureString(text, font, width - 2 * Edge).Height) + LogicalToDeviceUnits(12));
    }

    int Edge => LogicalToDeviceUnits(12);

    protected override void OnPaint(PaintEventArgs e)
    {
        _colors.FillBack(e.Graphics, ClientRectangle);
        e.Graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var brush = new SolidBrush(_colors.Text);
        e.Graphics.DrawString(Text, Font, brush, new RectangleF(Edge, LogicalToDeviceUnits(6), Width - 2 * Edge, Height));
    }
}

// Draws the menu: rounded highlights, device icons, and a bar in the accent colour and a green status for each device in use.
class MenuRenderer(MenuColors colors) : ToolStripRenderer
{
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) =>
        colors.FillBack(e.Graphics, new Rectangle(Point.Empty, e.ToolStrip.Size));

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        // Headings (which can't be clicked) and the status on the right are drawn fainter.
        var isStatus = e.Item is ToolStripMenuItem item && item.ShortcutKeyDisplayString is { Length: > 0 } s && e.Text == s;
        if (isStatus && !e.Item.Enabled) return; // the status of a heading only reserves room; see TrayApp.cs
        var font = e.TextFont ?? e.Item.Font;
        if (isStatus && e.Item is DeviceItem device)
        {
            // The notes of a device, each in its own colour, placed from right to left. Only devices in use have green ones.
            var area = e.TextRectangle;
            foreach (var (text, green) in device.Notes.Reverse())
            {
                colors.DrawText(e.Graphics, text, font, area, green && device.Checked ? colors.On : colors.Faint, e.TextFormat);
                area.Width -= TextRenderer.MeasureText(e.Graphics, text, font, Size.Empty, TextFormatFlags.NoPadding).Width + font.Height / 2;
            }
            return;
        }
        colors.DrawText(e.Graphics, e.Text, font, e.TextRectangle, !e.Item.Enabled || isStatus ? colors.Faint : colors.Text, e.TextFormat);
    }

    // Everything on a line except its text. Headings can't be chosen, so they don't light up under the mouse.
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Enabled) return;
        var g = e.Graphics;
        int Px(int value) => e.Item.Owner?.LogicalToDeviceUnits(value) ?? value;
        var inUse = e.Item is DeviceItem { Checked: true };
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // A device in use has a pale background in the accent colour; the line under the mouse gets darker (or lighter).
        void Fill(Color color)
        {
            using var brush = new SolidBrush(color);
            Theme.FillRounded(g, brush, Px(4), Px(1), e.Item.Width - Px(8), e.Item.Height - Px(2), Px(5));
        }
        if (inUse) Fill(Color.FromArgb(colors.Light ? 32 : 44, colors.Accent));
        if (e.Item.Selected) Fill(colors.Hover);
        if (inUse)
        {
            using var bar = new SolidBrush(colors.Accent);
            Theme.FillRounded(g, bar, Px(4), e.Item.Height / 4f, Px(3), e.Item.Height / 2f, Px(3) / 2f);
        }
        g.SmoothingMode = SmoothingMode.Default;

        if (e.Item is DeviceItem device)
        {
            using var font = new Font("Segoe MDL2 Assets", Px(16), GraphicsUnit.Pixel);
            colors.DrawText(g, Theme.Symbol(device.Kind), font, new Rectangle(Px(9), 0, Px(20), e.Item.Height), inUse ? colors.Accent : colors.Faint,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    // The tick of a chosen option. Devices have none: the bar and the background already show which are in use.
    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        if (e.Item is DeviceItem) return;
        using var font = new Font("Segoe MDL2 Assets", e.Item.Font.Size);
        colors.DrawText(e.Graphics, "\uE73E", font, e.ImageRectangle, colors.Accent,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoClipping);
    }

    // A thin line that stays away from the edges.
    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        var edge = e.Item.Owner?.LogicalToDeviceUnits(12) ?? 12;
        using var pen = new Pen(colors.Line);
        e.Graphics.DrawLine(pen, edge, e.Item.Height / 2, e.Item.Width - edge, e.Item.Height / 2);
    }
}

// A menu whose lines can also be chosen with the number keys 1 to 9.
class NumberMenu : ContextMenuStrip
{
    public Dictionary<Keys, ToolStripItem> Numbers { get; } = [];

    MenuColors? _colors;

    // Gives the menu its colours and, with glass, blurs what is behind it. Windows does the blurring.
    public void UseLook(MenuColors colors)
    {
        _colors = colors;
        Renderer = new MenuRenderer(colors);
        AskForLook(colors);
    }

    // The wishes below are lost when the menu gets a new window, for example on a screen with another scaling,
    // so they are repeated each time it opens.
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (_colors != null) AskForLook(_colors);
    }

    // Tells Windows how to show the window of the menu.
    void AskForLook(MenuColors colors)
    {
        // Setting 20: dark or light glass. Setting 33, value 2: rounded corners. Setting 38: 3 is glass, 1 is none.
        void Ask(int setting, int value) => Native.DwmSetWindowAttribute(Handle, setting, ref value, sizeof(int));
        Ask(20, colors.Light ? 0 : 1);
        Ask(33, 2);
        Ask(38, colors.Glass ? 3 : 1);
        // Lets the glass cover the whole menu (-1) instead of only its frame, which it doesn't have.
        var size = colors.Glass ? -1 : 0;
        var margins = new Margins { Left = size, Right = size, Top = size, Bottom = size };
        Native.DwmExtendFrameIntoClientArea(Handle, ref margins);
    }

    protected override bool ProcessCmdKey(ref Message message, Keys key)
    {
        // The number pad works the same as the number row.
        var code = key & Keys.KeyCode;
        if (code is >= Keys.NumPad1 and <= Keys.NumPad9) key = key - Keys.NumPad1 + Keys.D1;
        if (!Numbers.TryGetValue(key, out var item)) return base.ProcessCmdKey(ref message, key);
        Close();
        item.PerformClick();
        return true;
    }
}
