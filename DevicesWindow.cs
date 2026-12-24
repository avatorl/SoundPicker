// The settings window: lists every sound device, wired and Bluetooth, with a tick box
// for each one that should appear when the tray icon is clicked. Below the list are the
// volumes that headphones and speakers get when they are chosen.

namespace SoundPicker;

public class DevicesWindow : Form
{
    readonly Settings _settings;
    readonly Action _kindChanged;
    readonly ListView _list = new()
    {
        Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true,
        ShowGroups = true, HeaderStyle = ColumnHeaderStyle.Nonclickable, BorderStyle = BorderStyle.None
    };
    readonly Label _note = new()
    {
        Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10),
        Text = "Tick the devices you want to see when you click the tray icon. Changes are saved at once.\n"
            + "Wrong type (icon)? Right-click a speaker or headphones to change it."
    };
    bool _loading = true;

    public DevicesWindow(Settings settings, Action kindChanged)
    {
        _kindChanged = kindChanged;
        _settings = settings;
        Text = "Sound Picker - settings";
        Font = new Font("Segoe UI", 10f);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        Icon = Theme.CreateIcon(new(DeviceKind.Headphones, IconStatus.InUse, 32));
        ClientSize = new Size(LogicalToDeviceUnits(760), LogicalToDeviceUnits(700));
        var (icon, font) = (Icon, Font);
        Disposed += (_, _) => { icon.Dispose(); font.Dispose(); };
        _list.Columns.Add("Device", LogicalToDeviceUnits(450));
        _list.Columns.Add("Type", LogicalToDeviceUnits(110));
        _list.Columns.Add("Status now", LogicalToDeviceUnits(160));
        Controls.Add(_list);
        Controls.Add(_note);
        Controls.Add(VolumeRow());
        _list.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) OfferKinds(e.Location); };
        _list.ItemChecked += (_, e) => SaveChoice(e.Item);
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
                    var item = new ListViewItem([d.Name, "", ""], group) { Tag = d };
                    _list.Items.Add(item);
                    ShowState(item, d);
                }
            }
        _list.EndUpdate();
        _loading = false;
    }

    // Fills in a line's type, status, colour and tick.
    void ShowState(ListViewItem item, AudioDevice device)
    {
        var kind = _settings.KindOf(device);
        item.SubItems[1].Text = KindText(kind);
        item.SubItems[2].Text = device.StatusText;
        item.ForeColor = kind switch
        {
            DeviceKind.Headphones => Color.FromArgb(0, 60, 150), // blue
            DeviceKind.Speaker => Color.FromArgb(0, 90, 40), // green
            DeviceKind.Microphone => Color.FromArgb(105, 55, 10), // brown
            _ => Color.FromArgb(70, 70, 70) // dark grey
        };
        item.Checked = _settings.IsShown(device);
    }

    // Remembers a tick the user added or removed.
    void SaveChoice(ListViewItem item)
    {
        if (_loading || item.Tag is not AudioDevice device || _settings.IsShown(device) == item.Checked) return;
        _settings.Shown[device.Key] = item.Checked;
        Save();
    }

    static string KindText(DeviceKind kind) => kind == DeviceKind.Screen ? "TV or screen" : kind.ToString();

    // Lets the user correct the type of the speaker or headphones under the mouse.
    void OfferKinds(Point position)
    {
        if (_list.GetItemAt(position.X, position.Y) is not { Tag: AudioDevice { Flow: Flow.Output } device } item) return;
        var menu = new ContextMenuStrip();
        foreach (var kind in new[] { DeviceKind.Speaker, DeviceKind.Headphones, DeviceKind.Screen })
            menu.Items.Add(new ToolStripMenuItem(KindText(kind), null, (_, _) => SetKind(item, device, kind))
                { Checked = _settings.KindOf(device) == kind });
        // Removed only after the click has been handled.
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(_list, position);
    }

    void SetKind(ListViewItem item, AudioDevice device, DeviceKind kind)
    {
        _settings.Kinds[device.Key] = kind;
        ShowState(item, device);
        Save();
        _kindChanged();
    }

    void Save()
    {
        if (!_settings.Save())
            MessageBox.Show(this, "Your choice works for now but could not be saved, so it will be lost when Sound Picker closes.\n\n"
                + $"Technical details are in {Log.FilePath}", "Sound Picker", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}
