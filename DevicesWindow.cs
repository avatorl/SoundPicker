// The settings window: lists every sound device, wired and Bluetooth, with a tick box
// for each one that should appear when the tray icon is clicked, and another for the amplifier.
// Below the list are the volumes that headphones and speakers get when they are chosen, the choice of light or dark, the
// options of the program as tick boxes, and the version, which opens the GitHub page.

using System.Runtime.InteropServices;

namespace SoundPicker;

// One tick box: its text (which can change, for example when a key is taken), whether it is on, and how to switch it.
public record WindowOption(Func<string> Text, Func<bool> IsOn, Action Switch);

// A list with group headings like those in the menu. Windows always writes them in dark blue, which can't be
// read on a dark window, and offers no way to change that, so they are drawn here instead.
class DeviceList : ListView
{
    readonly MenuColors _colors;

    public DeviceList(MenuColors colors)
    {
        _colors = colors;
        Dock = DockStyle.Fill;
        View = View.Details;
        CheckBoxes = FullRowSelect = ShowGroups = ShowItemToolTips = true;
        HeaderStyle = ColumnHeaderStyle.Nonclickable;
        BorderStyle = BorderStyle.None;
    }

    protected override void WndProc(ref Message message)
    {
        base.WndProc(ref message);
        // Windows asks how to draw a part of the list. The numbers are the places of the facts in its question.
        const int question = 0x2000 + 0x4E, drawing = -12, beforeDrawing = 1, group = 1, alreadyDrawn = 4;
        if (message.Msg != question || Marshal.ReadInt32(message.LParam, 16) != drawing
            || Marshal.ReadInt32(message.LParam, 24) != beforeDrawing || Marshal.ReadInt32(message.LParam, 92) != group) return;

        // The heading is the space between the top of the group and its first device.
        var top = Marshal.ReadInt32(message.LParam, 44);
        var first = Groups.Cast<ListViewGroup>().Where(g => g.Items.Count > 0).Select(g => g.Items[0])
            .Where(i => i.Bounds.Top > top).MinBy(i => i.Bounds.Top);
        if (first?.Group == null) return;
        using var g = Graphics.FromHdc(Marshal.ReadIntPtr(message.LParam, 32));
        DrawHeading(g, first.Group.Header, Rectangle.FromLTRB(LogicalToDeviceUnits(9), top, ClientSize.Width - LogicalToDeviceUnits(10), first.Bounds.Top));
        message.Result = alreadyDrawn;
    }

    // Writes the heading, followed by a line up to the right edge, as Windows does.
    void DrawHeading(Graphics g, string text, Rectangle area)
    {
        // Black means that the window is see-through here; see UseBackground.
        g.SetClip(new Rectangle(0, area.Top, ClientSize.Width, area.Height));
        g.Clear(BackColor.ToArgb() == Color.Black.ToArgb() ? Color.Transparent : BackColor);
        using var font = new Font(Font.FontFamily, Font.Size * 0.9f, Font.Unit);
        const TextFormatFlags place = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        TextRenderer.DrawText(g, text, font, area, _colors.Faint, place);
        var start = area.Left + TextRenderer.MeasureText(g, text, font, area.Size, place).Width;
        using var line = new Pen(_colors.Line);
        if (start < area.Right) g.DrawLine(line, start, area.Top + area.Height / 2, area.Right, area.Top + area.Height / 2);
    }
}

public class DevicesWindow : Form
{
    readonly Settings _settings;
    readonly Action _kindChanged, _pcVolumeChanged, _lookChanged, _startAgain;
    readonly List<RadioButton> _looks = []; // the choices of light or dark
    readonly MenuColors _colors = new(!Application.IsDarkModeEnabled); // the same colours as the menu
    readonly DeviceList _list;
    readonly Label _note = new()
    {
        Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10),
        Text = "Tick the devices you want to see when you click the tray icon. Changes are saved at once.\n"
            + "Right-click a device to rename it, or to correct its type (icon).\n"
            + "Bluetooth speaker always at full volume? Tick it under Volume on PC to let the PC control it."
    };
    // The columns after the name show symbols from the Windows icon font.
    const int TypeColumn = 1, ConnectedColumn = 2, PcColumn = 3, AmplifierColumn = 4;
    readonly Font _symbols = new("Segoe MDL2 Assets", 12f);
    bool _loading = true;
    // Without the engine, for example if only the program file was downloaded, nothing about the amplifier is shown.
    readonly bool _engine = AmplifierSetup.EngineIsAvailable;
    bool _switching; // the amplifier is being added or removed right now

    public DevicesWindow(Settings settings, Action kindChanged, Action pcVolumeChanged, Action lookChanged, Action startAgain, List<WindowOption> options)
    {
        _startAgain = startAgain;
        _lookChanged = lookChanged;
        _pcVolumeChanged = pcVolumeChanged;
        _kindChanged = kindChanged;
        _settings = settings;
        _list = new DeviceList(_colors);
        if (_engine) _note.Text += "\nTick a device under Amplifier to make it louder than 100% or change its tone; the menu then offers both.";
        HandleCreated += (_, _) => UseBackground();
        Text = "Sound Picker - settings";
        Font = new Font("Segoe UI", 10f);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        Icon = Theme.CreateIcon(new(DeviceKind.Headphones, IconStatus.InUse, 32));
        // On a small screen the window is made lower, so that the options at the bottom stay visible.
        var room = Screen.FromPoint(Cursor.Position).WorkingArea.Height - LogicalToDeviceUnits(60);
        ClientSize = new Size(LogicalToDeviceUnits(760), Math.Min(LogicalToDeviceUnits(840), room));
        var (icon, font) = (Icon, Font);
        Disposed += (_, _) => { icon.Dispose(); font.Dispose(); _symbols.Dispose(); };
        _list.Columns.Add("Device", LogicalToDeviceUnits(340));
        _list.Columns.Add("Type", LogicalToDeviceUnits(65), HorizontalAlignment.Center);
        _list.Columns.Add("Connected", LogicalToDeviceUnits(95), HorizontalAlignment.Center);
        _list.Columns.Add("Volume on PC", LogicalToDeviceUnits(115), HorizontalAlignment.Center);
        if (_engine) _list.Columns.Add("Amplifier", LogicalToDeviceUnits(95), HorizontalAlignment.Center);
        Controls.Add(_list);
        Controls.Add(_note);
        Controls.Add(VolumeRow());
        Controls.Add(LookRow());
        Controls.Add(OptionRows(options));
        Controls.Add(LinkRow());
        _list.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right) OfferChanges(e.Location);
            // A click on the tick box for the volume on the PC, or for the amplifier, switches it.
            else if (e.Button == MouseButtons.Left && _list.HitTest(e.Location) is { Item: { Tag: AudioDevice device } item, SubItem: { } cell })
            {
                var column = item.SubItems.IndexOf(cell);
                if (column == PcColumn && CanControlOnPc(device)) SwitchPcVolume(item, device);
                else if (column == AmplifierColumn && CanAmplify(device)) SwitchAmplifier(device);
            }
        };
        _list.ItemChecked += (_, e) => SaveChoice(e.Item);
        _list.AfterLabelEdit += (_, e) => FinishRename(e);
    }

    // Gives the window and its list the same background.
    void UseBackground()
    {
        Theme.UseWindowBackground(this, _colors);
        (_list.BackColor, _list.ForeColor) = (BackColor, ForeColor);
    }

    // The line at the bottom, with a number box for each start volume.
    FlowLayoutPanel VolumeRow()
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(7) };
        void AddText(string text) => row.Controls.Add(new Label { Text = text, AutoSize = true, Margin = new Padding(3, 6, 3, 3) });

        void AddBox(string name, int value, Action<int> remember)
        {
            var box = new NumericUpDown
            {
                Minimum = 1, Maximum = 100, Increment = 5, Value = value,
                Width = LogicalToDeviceUnits(60), AccessibleName = $"{name} volume in percent"
            };
            // Its own dark colours, because with the standard ones .NET loses a brush each time the window is opened.
            if (!_colors.Light) (box.BackColor, box.ForeColor) = (MenuColors.Grey(50), MenuColors.Grey(205));
            void Store()
            {
                if ((int)box.Value == value) return;
                value = (int)box.Value;
                remember(value);
                Save();
            }
            box.ValueChanged += (_, _) => Store();
            FormClosing += (_, _) => Store(); // a number just typed counts even if the window is closed at once
            AddText($"{name}:");
            row.Controls.Add(box);
            AddText("%   ");
        }

        AddText("Volume when chosen:  ");
        AddBox("Headphones", _settings.HeadphonesVolume, v => _settings.HeadphonesVolume = v);
        AddBox("Speakers", _settings.SpeakersVolume, v => _settings.SpeakersVolume = v);
        return row;
    }

    // The choice of light or dark, on one line.
    FlowLayoutPanel LookRow()
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(7, 0, 7, 3) };
        row.Controls.Add(new Label { Text = "Light or dark:  ", AutoSize = true, Margin = new Padding(3, 4, 3, 3) });
        foreach (var (look, text) in new[] { (Look.SameAsWindows, "Same as Windows"), (Look.Light, "Light"), (Look.Dark, "Dark") })
        {
            var button = new RadioButton { Text = text, AutoSize = true, Checked = _settings.Look == look, AccessibleName = $"Light or dark: {text}" };
            button.CheckedChanged += (_, _) =>
            {
                if (!button.Checked) return; // the one that was chosen before
                _settings.Look = look;
                Save();
                _lookChanged();
            };
            _looks.Add(button);
            row.Controls.Add(button);
        }
        return row;
    }

    // Puts the keyboard back on the choice of light or dark, after the window was opened again because of it.
    public void FocusLook() => _looks.Find(b => b.Checked)?.Focus();

    // The tick boxes for the options, one below the other.
    FlowLayoutPanel OptionRows(List<WindowOption> options)
    {
        var rows = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(7, 0, 7, 0) };
        foreach (var option in options)
        {
            // The tick follows what the option really is, so it stays as it was if switching fails.
            var box = new CheckBox { AutoSize = true, AutoCheck = false, UseMnemonic = false, MaximumSize = new Size(LogicalToDeviceUnits(735), 0) };
            void ShowOption() => (box.Text, box.Checked) = (option.Text(), option.IsOn());
            ShowOption();
            box.Click += (_, _) =>
            {
                Try(option.Switch, "This option could not be changed. Please try again.");
                ShowOption();
                Save();
            };
            rows.Controls.Add(box);
        }
        return rows;
    }

    // The last line: the version, which opens the GitHub page if there is one.
    FlowLayoutPanel LinkRow()
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(7) };
        var text = $"Version {AppInfo.Version}";
        if (AppInfo.RepositoryUrl != null)
        {
            var link = new LinkLabel { Text = text, AutoSize = true, Margin = new Padding(3) };
            link.LinkColor = link.ActiveLinkColor = _colors.Accent;
            link.LinkClicked += (_, _) => Try(AppInfo.OpenRepository, "Windows could not open this page. Please try again.");
            row.Controls.Add(link);
        }
        else row.Controls.Add(new Label { Text = text, AutoSize = true, Margin = new Padding(3) });
        return row;
    }

    // Runs an action, and explains in plain words if it fails.
    void Try(Action action, string problem)
    {
        try { action(); }
        catch (Exception e)
        {
            Log.Write(e.ToString());
            MessageBox.Show(this, $"{problem}\n\nTechnical details are in {Log.FilePath}", "Sound Picker", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // Shows the window with the current devices, in four groups.
    public void ShowDevices()
    {
        // The window must be on screen before it is filled. Otherwise Windows sets the ticks
        // again when it appears, which looks as if the user had clicked every one of them.
        Show();
        Activate();
        var devices = AudioDevices.List();
        _loading = true; // filling in the ticks must not count as the user changing them
        _list.BeginUpdate();
        _list.Items.Clear();
        _list.Groups.Clear();
        foreach (var flow in Enum.GetValues<Flow>())
            foreach (var bluetooth in new[] { true, false })
            {
                var group = new ListViewGroup((flow == Flow.Output ? "Speakers and headphones" : "Microphones")
                    + (bluetooth ? " - Bluetooth (paired)" : " - wired, built-in and virtual"));
                _list.Groups.Add(group);
                // Devices that can be used now come first.
                foreach (var d in devices.Where(d => d.Flow == flow && d.IsBluetooth == bluetooth).OrderBy(d => !d.IsActive))
                {
                    var item = new ListViewItem([d.Name, "", "", "", ""], group) { Tag = d, UseItemStyleForSubItems = false };
                    _list.Items.Add(item);
                    ShowState(item, d);
                }
            }
        _list.EndUpdate();
        _loading = false;
    }

    // Fills in a line's symbols, colour and tick.
    void ShowState(ListViewItem item, AudioDevice device)
    {
        var kind = _settings.KindOf(device);
        item.ToolTipText = $"{KindText(kind)}, {device.StatusText}"; // the symbols in words
        // Dark shades on a light window, light shades on a dark one.
        var dark = !_colors.Light;
        item.ForeColor = kind switch
        {
            DeviceKind.Headphones => dark ? Color.FromArgb(140, 190, 255) : Color.FromArgb(0, 60, 150), // blue
            DeviceKind.Speaker => dark ? Color.FromArgb(130, 215, 155) : Color.FromArgb(0, 90, 40), // green
            DeviceKind.Microphone => dark ? Color.FromArgb(230, 180, 130) : Color.FromArgb(105, 55, 10), // brown
            _ => MenuColors.Grey(dark ? 200 : 70) // grey
        };
        void ShowSymbol(int column, string symbol, Color color)
        {
            var cell = item.SubItems[column];
            (cell.Text, cell.Font, cell.ForeColor) = (symbol, _symbols, color);
        }

        var pale = MenuColors.Grey(dark ? 95 : 200);
        ShowSymbol(TypeColumn, Theme.Symbol(kind), item.ForeColor);
        // A green tick if the device can be used now, otherwise a pale cross.
        if (device.IsActive) ShowSymbol(ConnectedColumn, "\uE73E", dark ? Color.FromArgb(60, 200, 110) : Color.FromArgb(0, 150, 60));
        else ShowSymbol(ConnectedColumn, "\uE711", pale);
        // Tick boxes, ticked or empty: whether the PC controls the volume, and whether the device has the amplifier.
        void ShowBox(int column, bool on) => ShowSymbol(column, on ? "\uE73A" : "\uE739", on ? _colors.Accent : MenuColors.Grey(dark ? 150 : 130));
        if (CanControlOnPc(device)) ShowBox(PcColumn, _settings.PcVolume.Contains(device.Key));
        if (CanAmplify(device))
        {
            var on = EqualizerApo.Handles(device.Id);
            ShowBox(AmplifierColumn, on);
            if (on) item.ToolTipText += ", with amplifier";
        }
        item.Checked = _settings.IsShown(device);
    }

    // Only Bluetooth speakers and headphones can ignore the volume; on others the sound would be lowered twice.
    static bool CanControlOnPc(AudioDevice device) => device is { IsBluetooth: true, Flow: Flow.Output };

    bool CanAmplify(AudioDevice device) => _engine && device.Flow == Flow.Output && AmplifierSetup.IsPossible(device.Id);

    // Remembers a tick the user added or removed.
    void SaveChoice(ListViewItem item)
    {
        if (_loading || item.Tag is not AudioDevice device || _settings.IsShown(device) == item.Checked) return;
        _settings.Shown[device.Key] = item.Checked;
        Save();
    }

    static string KindText(DeviceKind kind) => kind == DeviceKind.Screen ? "TV or screen" : kind.ToString();

    // Lets the user change the device under the mouse: its name, the type of a speaker or headphones, and
    // who controls the volume of a Bluetooth one.
    void OfferChanges(Point position)
    {
        if (_list.GetItemAt(position.X, position.Y) is not { Tag: AudioDevice device } item) return;

        var menu = new NumberMenu();
        menu.UseLook(_colors);
        foreach (var kind in device.Flow == Flow.Output ? new[] { DeviceKind.Speaker, DeviceKind.Headphones, DeviceKind.Screen } : [])
            menu.Items.Add(new ToolStripMenuItem(KindText(kind), null, (_, _) => SetKind(item, device, kind))
                { Checked = _settings.KindOf(device) == kind });
        if (CanControlOnPc(device))
        {
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Control the volume on the PC", null, (_, _) => SwitchPcVolume(item, device))
                { Checked = _settings.PcVolume.Contains(device.Key) });
        }
        if (CanAmplify(device))
            menu.Items.Add(new ToolStripMenuItem("Amplifier and equalizer", null, (_, _) => BeginInvoke(() => SwitchAmplifier(device)))
                { Checked = EqualizerApo.Handles(device.Id) });
        if (menu.Items.Count > 0) menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Rename", null, (_, _) => BeginInvoke(() => StartRename(item, device)));
        if (_settings.Renamed.ContainsKey(DeviceNames.KeyOf(device)))
            menu.Items.Add($"Use the original name: {device.OriginalName.Replace("&", "&&")}", null, // a single "&" would underline a letter
                (_, _) => BeginInvoke(() => Rename(device, null)));
        // Removed only after the click has been handled. The main thread does it, not this window, because the
        // window may be closing at the same moment.
        var mainThread = SynchronizationContext.Current;
        menu.Closed += (_, _) => mainThread?.Post(_ => menu.Dispose(), null);
        menu.Show(_list, position);
    }

    void SetKind(ListViewItem item, AudioDevice device, DeviceKind kind)
    {
        _settings.Kinds[device.Key] = kind;
        ShowState(item, device);
        Save();
        _kindChanged();
    }

    // Lets the user type a new name in the list itself. Typing is allowed only for this moment, because
    // otherwise a slow double-click would start it on any line. The model in brackets can't be changed, so it is left out.
    void StartRename(ListViewItem item, AudioDevice device)
    {
        item.Text = DeviceNames.Changeable(_settings, device);
        _list.LabelEdit = true;
        item.BeginEdit();
    }

    // Called when the user has pressed Enter or Esc, or clicked elsewhere. The list is filled again
    // afterwards, because one gadget can have several lines.
    void FinishRename(LabelEditEventArgs e)
    {
        e.CancelEdit = true;
        var item = _list.Items[e.Item];
        var name = e.Label?.Trim(); // nothing if the text wasn't changed
        BeginInvoke(() =>
        {
            _list.LabelEdit = false;
            if (item.Tag is not AudioDevice device) return;
            item.Text = device.Name; // the full name again, in case nothing changes
            if (!string.IsNullOrEmpty(name)) Rename(device, name.Length > 60 ? name[..60].Trim() : name);
        });
    }

    // Gives a device a new name, or its original one if "name" is null.
    void Rename(AudioDevice device, string? name)
    {
        Try(() =>
        {
            if (!DeviceNames.Rename(_settings, device, name))
                MessageBox.Show(this, "Sound Picker uses the new name, but Windows did not accept it for every part of this device. "
                    + $"Other programs may show the old name. You can try again.\n\nTechnical details are in {Log.FilePath}",
                    "Sound Picker", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }, "This device could not be renamed. Please try again.");
        Save();
        _kindChanged();
        ShowDevices();
    }

    // Turns lowering the sound on the PC on or off for one device.
    void SwitchPcVolume(ListViewItem item, AudioDevice device)
    {
        static List<string> Without(List<string> keys, string key) => [.. keys.Where(k => k != key)];
        var (on, off) = (Without(_settings.PcVolume, device.Key), Without(_settings.PcVolumeEnded, device.Key));
        if (_settings.PcVolume.Contains(device.Key)) off.Add(device.Key);
        else on.Add(device.Key);
        (_settings.PcVolume, _settings.PcVolumeEnded) = (on, off);
        ShowState(item, device);
        Save();
        _pcVolumeChanged();
    }

    // Adds the amplifier to a device or removes it. Windows asks for permission, and then all sound stops for a few
    // seconds. Meanwhile further clicks on the amplifier are ignored. The list isn't disabled for that, because Windows
    // would then draw it in white.
    async void SwitchAmplifier(AudioDevice device)
    {
        void Tell(string text) => MessageBox.Show(this, text, "Sound Picker", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        if (_switching) return;
        var on = !EqualizerApo.Handles(device.Id);
        if (on && AudioDevices.GetState(device.Id) != DeviceState.Active)
        {
            Tell($"Connect {device.Name} first, and then tick it again. Sound Picker has to check whether the amplifier works with it.");
            return;
        }
        var result = SetupResult.Failed;
        _switching = true;
        UseWaitCursor = true;
        try { result = await AmplifierSetup.Switch(device.Id, on); }
        catch (Exception e) { Log.Write(e.ToString()); }
        UseWaitCursor = _switching = false;
        if (IsDisposed)
        {
            // The user closed the window meanwhile; the program must still notice that the sound was restarted.
            if (result != SetupResult.Cancelled) _startAgain();
            return;
        }
        if (result == SetupResult.Cancelled) return;
        if (result == SetupResult.Failed)
            Tell($"The amplifier could not be switched {(on ? "on" : "off")} for {device.Name}. Please try again. "
                + $"If it keeps failing, restart the PC first.\n\nTechnical details are in {Log.FilePath}");
        else if (result == SetupResult.Unsupported)
            Tell($"The amplifier doesn't work with {device.Name}, because Windows doesn't use it for this device. Everything was put back as it was.");
        _startAgain();
    }

    void Save()
    {
        if (!_settings.Save())
            MessageBox.Show(this, "Your choice works for now but could not be saved, so it will be lost when Sound Picker closes.\n\n"
                + $"Technical details are in {Log.FilePath}", "Sound Picker", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}
