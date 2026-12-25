// The appearance of the menu and tray icon, following the Windows light or dark theme.

using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace SoundPicker;

// What the colour of the tray icon tells: a device is in use, a chosen one is being
// connected, a chosen one didn't answer, or there is no sound device at all.
public enum IconStatus { InUse, Connecting, NoAnswer, NoDevice }

// Everything the tray icon shows. VolumeStep is 0 (silent) to 10 (full); Size is in pixels.
// TwoDevices replaces the shape of the device by a 2.
public readonly record struct IconLook(DeviceKind Kind, IconStatus Status, int Size,
    bool SoundOff = false, bool MicrophoneOff = false, int VolumeStep = 10, bool TwoDevices = false);

public static class Theme
{
    // Whether the user chose the light theme for apps in Windows.
    public static bool AppsAreLight
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value != 0;
        }
    }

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

    static void FillRounded(Graphics g, Brush brush, float x, float y, float width, float height, float radius)
    {
        using var path = new GraphicsPath();
        path.AddRoundedRectangle(new RectangleF(x, y, width, height), new SizeF(radius * 2, radius * 2));
        g.FillPath(brush, path);
    }
}

// Background colours for the menu.
class MenuColors(bool light) : ProfessionalColorTable
{
    public Color Back { get; } = light ? Color.FromArgb(249, 249, 249) : Color.FromArgb(44, 44, 44);
    public Color Hover { get; } = light ? Color.FromArgb(229, 229, 229) : Color.FromArgb(64, 64, 64);
    public Color Line { get; } = light ? Color.FromArgb(215, 215, 215) : Color.FromArgb(75, 75, 75);
    public Color Text { get; } = light ? Color.FromArgb(27, 27, 27) : Color.White;
    public Color Faint { get; } = light ? Color.FromArgb(96, 96, 96) : Color.FromArgb(175, 175, 175);

    public override Color ToolStripDropDownBackground => Back;
    public override Color ImageMarginGradientBegin => Back;
    public override Color ImageMarginGradientMiddle => Back;
    public override Color ImageMarginGradientEnd => Back;
    public override Color MenuBorder => Line;
    public override Color MenuItemBorder => Hover;
    public override Color MenuItemSelected => Hover;
    public override Color SeparatorDark => Line;
    public override Color SeparatorLight => Back;
}

// Draws the menu's text and tick marks in the theme's colours.
class MenuRenderer(MenuColors colors) : ToolStripProfessionalRenderer(colors)
{
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        // Headings (which can't be clicked) and the status on the right are drawn fainter.
        var isStatus = e.Item is ToolStripMenuItem item && item.ShortcutKeyDisplayString is { Length: > 0 } s && e.Text == s;
        TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle,
            !e.Item.Enabled || isStatus ? colors.Faint : colors.Text, e.TextFormat);
    }

    // Headings can't be chosen, so they don't light up under the mouse.
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (e.Item.Enabled) base.OnRenderMenuItemBackground(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        using var font = new Font("Segoe MDL2 Assets", e.Item.Font.Size);
        TextRenderer.DrawText(e.Graphics, "\uE73E", font, e.ImageRectangle, colors.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoClipping);
    }
}

// A menu whose lines can also be chosen with the number keys 1 to 9.
class NumberMenu : ContextMenuStrip
{
    public Dictionary<Keys, ToolStripItem> Numbers { get; } = [];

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
