// The tray icon and its menu: click the icon, click a device, done.
// If the chosen Bluetooth device isn't connected, it is asked to connect and the sound
// moves to it as soon as it becomes available.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SoundPicker;

public class TrayApp : ApplicationContext
{
    // How often and how long a Bluetooth device is asked to connect, and how long the choice
    // is protected after it has connected.
    const int Attempts = 5;
    static readonly TimeSpan AttemptGap = TimeSpan.FromSeconds(12);
    static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(5);

    // A device the user chose that wasn't connected at the time.
    class Waiting(AudioDevice device)
    {
        public readonly AudioDevice Device = device;
        public readonly DateTime Chosen = DateTime.UtcNow;
        public int Tries;
        public DateTime LastTry;
        public bool Busy;             // a connection request is being sent right now
        public bool ToldBluetoothOff;
        public bool GaveUpTrying;     // stopped asking, but still switches if the device appears
        public bool Dropped;          // was in use and disconnected by itself; it doesn't get the start volume again
        public DateTime? ConnectedAt;
        // The defaults of the other kind (microphones when a speaker was chosen, and vice versa).
        public readonly Dictionary<Role, string> OtherDefaults = [];
    }

    readonly Dictionary<Flow, Waiting> _waiting = [];
    readonly Settings _settings = Settings.Load();
    readonly NumberMenu _menu = new() { ShowImageMargin = true, Font = new Font("Segoe UI", 10f) };
    readonly NotifyIcon _tray = new();
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 }; // runs only while a device is awaited
    // Runs only while the menu is open; catches changes that came at a bad moment.
    readonly System.Windows.Forms.Timer _menuRefresh = new() { Interval = 5000 };
    readonly RegisteredWaitHandle _openSignal;
    readonly VolumeWatch _soundVolume, _micVolume; // follow the volume of the two devices in use
    DeviceWatcher? _watcher; // nothing if Windows sound isn't ready yet
    HotKeys? _hotKeys;       // nothing while switched off
    VolumeKeys? _volumeKeys; // nothing while switched off
    VolumeBar? _volumeBar;   // created when it is first needed
    readonly VolumePopup _windowsPopup = new(); // hides the volume popup of Windows
    readonly VolumePopup _lenovoPopup = new(lenovo: true); // hides the microphone popup of Lenovo laptops
    readonly PcVolume _pcVolume; // lowers the sound for speakers that ignore the volume
    readonly SilentDrop _drop; // keeps the PC silent when Bluetooth headphones disconnect
    AudioDevice? _second;    // the device that plays the same sound as the one in use, if the user added one
    bool _secondIsNew;       // it still has to get its start volume
    SoundCopy? _copy;        // copies the sound to it; nothing while one of the two isn't available
    VolumeBalance _balance = new(); // how loud the two are compared with each other
    int _copyFailures;       // how often in a row copying stopped soon after it was started
    long _copyTriedAt;       // when it was last started, in milliseconds since Windows started
    // Runs once, some time after copying stopped unexpectedly, to try again.
    readonly System.Windows.Forms.Timer _copyRetry = new() { Interval = 2000 };
    // Runs once after the sound has come back, before the devices muted meanwhile are turned on again.
    readonly System.Windows.Forms.Timer _release = new() { Interval = 3000 };
    long _reportedAt;        // when Windows last reported a change, to log how fast the reaction was
    string? _problem;        // shown at the top of the menu until the next choice
    string? _amplifierProblem; // the last one about the amplifier, to remove it once that works again
    int _changeReported;     // 1 while a reported change still has to be handled
    DevicesWindow? _devicesWindow;
    EqualizerWindow? _equalizerWindow;
    Point _menuPlace;       // where the menu was opened
    string _menuShows = ""; // summary of the devices in the menu, to notice changes
    DateTime _tooltipRead;

    // What was last read for the icon, and what the icon shows now.
    string? _outputInUse;
    DeviceKind _outputKind;
    bool _soundOff, _microphoneOff;
    int _volumeStep = 10; // in steps of 10%
    IconLook? _iconShown;

    public TrayApp(EventWaitHandle openRequested, Rectangle? settingsPlace = null)
    {
        DeviceNames.Use(_settings);
        Theme.Choice = _settings.Look;
        _drop = new SilentDrop(muted => { _settings.Silenced = [.. muted]; _settings.Save(); });
        _pcVolume = new PcVolume(() => _settings.PcVolume, () => _settings.PcVolumeEnded);
        _pcVolume.Refresh();
        _soundVolume = new VolumeWatch(ReportChange, () => _settings.UseVolumeSteps, HeadphoneButtonPressed);
        _micVolume = new VolumeWatch(ReportChange, muteSwitched: MicrophoneSwitched);
        _ = _menu.Handle; // creates the menu window now, so other threads can hand work to it
        // Ctrl+click on a speaker or headphones leaves the menu open, so that the result can be seen.
        _menu.Closing += (_, e) => e.Cancel = e.CloseReason == ToolStripDropDownCloseReason.ItemClicked
            && Control.ModifierKeys == Keys.Control && _menu.Items.Cast<ToolStripItem>().Any(i => i.Selected && i.Tag is Flow.Output);
        // Emptied only after the click that closed the menu has been handled.
        _menu.Closed += (_, _) =>
        {
            _menuRefresh.Stop();
            _menu.BeginInvoke(() => { if (!_menu.Visible) ClearMenu(); });
        };
        _menuRefresh.Tick += (_, _) => RefreshMenu();
        _timer.Tick += (_, _) => Guarded(CheckWaiting);
        _copyRetry.Tick += (_, _) => { _copyRetry.Stop(); Guarded(UpdateCopy); };
        _release.Tick += (_, _) => { _release.Stop(); Guarded(() => _drop.Release()); };

        // Turns on devices that were still muted when the PC was switched off, and notes the device in use.
        Guarded(() =>
        {
            _drop.EndEarlier(_settings.Silenced);
            if (_settings.StaySilent) _drop.Check(DateTime.UtcNow);
        });
        UpdateIcon();
        StartWatching();
        if (_settings.UseHotKeys) _hotKeys = new HotKeys(HotKeyPressed);
        if (_settings.UseVolumeSteps) _volumeKeys = new VolumeKeys(VolumeKeyPressed);
        _tray.MouseUp += (_, e) => { if (e.Button is MouseButtons.Left or MouseButtons.Right) Guarded(OpenMenu); };
        _tray.MouseMove += (_, _) => Guarded(UpdateTooltip);
        _tray.Text = "Sound Picker";
        _tray.Visible = true;

        // Starting the program again while it is running opens the menu of the running copy.
        _openSignal = ThreadPool.RegisterWaitForSingleObject(openRequested,
            (_, _) => _menu.BeginInvoke(() => Guarded(OpenMenu)), null, Timeout.Infinite, false);
        if (settingsPlace != null) _menu.BeginInvoke(() => Guarded(() => OpenDevicesWindow(settingsPlace)));
    }

    // Asks Windows to report device changes. Tried again when the menu is opened if it fails.
    void StartWatching()
    {
        try { _watcher ??= new DeviceWatcher(() => { _pcVolume.Refresh(); ReportChange(); }, MicrophoneChosen); }
        catch (COMException e) { Log.Write($"Windows can't report device changes yet: {e.Message}"); }
    }

    // Windows calls this when a sound device changes. The work is passed on to the program's
    // main thread. Several reports in a row, which are normal, are handled as one.
    void ReportChange()
    {
        if (Interlocked.Exchange(ref _changeReported, 1) == 1) return;
        _reportedAt = Environment.TickCount64;
        try { _menu.BeginInvoke(() => Guarded(HandleChange)); }
        catch (InvalidOperationException) { Interlocked.Exchange(ref _changeReported, 0); } // the program is closing
    }

    // Reacts at once: switches to an awaited device, and updates the icon and the open menu.
    void HandleChange()
    {
        Interlocked.Exchange(ref _changeReported, 0);
        if (_settings.StaySilent) CheckDropped(); // first, so that as little as possible is heard
        if (_waiting.Count > 0) CheckWaiting();
        else UpdateIcon();
        UpdateCopy();
        RefreshMenu();
        // Follows a microphone (or speaker) that the user picked elsewhere in the meantime.
        foreach (var w in _waiting.Values.Where(w => w is { ConnectedAt: null, Dropped: false })) RememberOtherDefaults(w);
    }

    // Keeps the PC silent if the Bluetooth headphones or speaker in use have just disconnected,
    // and waits for them to come back.
    void CheckDropped()
    {
        switch (_drop.Check(DateTime.UtcNow))
        {
            case DropEvent.Disconnected:
                Log.Write($"'{_drop.Dropped!.Name}' disconnected; the sound was turned off {Environment.TickCount64 - _reportedAt} ms after Windows reported it");
                // If the user is already waiting for another device, that one still counts.
                _waiting.TryAdd(Flow.Output, new Waiting(_drop.Dropped) { GaveUpTrying = true, Dropped = true });
                break;
            case DropEvent.OtherChosen: // in the Windows settings, for example
                StopWaitingForDropped();
                ReleaseSoon();
                break;
        }
    }

    // Starts the short wait again if devices are still muted after the sound has moved elsewhere.
    void ReleaseSoon()
    {
        _release.Stop();
        if (_drop.MustRelease) _release.Start();
    }

    // The headphones that disconnected are no longer awaited, because another device was chosen.
    void StopWaitingForDropped()
    {
        if (_waiting.TryGetValue(Flow.Output, out var w) && w.Dropped) _waiting.Remove(Flow.Output);
    }

    // Runs an action so that a sound-system hiccup gives a message instead of a crash.
    void Guarded(Action action)
    {
        try { action(); }
        catch (Exception e)
        {
            Log.Write(e.ToString());
            Report($"Windows did not respond as expected. Please try again. Details are in {Log.FilePath}");
        }
    }

    // Keeps a problem to show at the top of the menu. Nothing pops up; the icon shows the status.
    void Report(string problem) => _problem = problem;

    // ---- Menu ----

    // Shows the menu with the current devices at the mouse pointer.
    void OpenMenu()
    {
        FillMenu(AudioDevices.List(), AudioDevices.GetDefault(Flow.Output), AudioDevices.GetDefault(Flow.Input));
        _menuPlace = Cursor.Position;
        // Without this, the menu would stay open when the user clicks elsewhere.
        Native.SetForegroundWindow(_menu.Handle);
        _menu.Show(_menuPlace, ToolStripDropDownDirection.AboveLeft);
        _menuRefresh.Start();
        StartWatching();
        UpdateIcon(); // after showing the menu, so that it doesn't delay it
    }

    // Updates the open menu when a device was connected, disconnected or switched elsewhere.
    void RefreshMenu()
    {
        // Not while the user is dragging a slider: it would vanish under the mouse.
        if (!_menu.Visible || _menu.Items.OfType<WideItem>().Any(i => i.Control is VolumeSlider { IsDragging: true })) return;
        // If the sound system doesn't answer, the menu stays as it is until the next check.
        try
        {
            var devices = AudioDevices.List();
            var (output, input) = (AudioDevices.GetDefault(Flow.Output), AudioDevices.GetDefault(Flow.Input));
            if (Summary(devices, output, input) == _menuShows) return;
            FillMenu(devices, output, input);
            _menu.Show(_menuPlace, ToolStripDropDownDirection.AboveLeft); // the size may have changed
        }
        catch (COMException) { }
    }

    void HotKeyPressed(int number) => Guarded(() =>
    {
        if (number == HotKeys.Mute) SwitchMute();
        else ChooseByNumber(number);
    });

    // Opens the general volume: that of the output in use, or of both while two devices play the same sound.
    IVolume? OpenVolume(string id)
    {
        if (DeviceVolume.Open(id) is not { } first) return null;
        return _copy != null && _second != null && DeviceVolume.Open(_second.Id) is { } second ? new PairVolume(first, second, _balance) : first;
    }

    // Handles Alt+~ and the mute key: turns the sound off or on.
    void SwitchMute()
    {
        if (AudioDevices.GetDefault(Flow.Output) is not { } id) return;
        using var volume = OpenVolume(id);
        if (volume == null) return;
        volume.Muted = !volume.Muted;
        ShowVolumeBar(id, volume.Percent, volume.Muted, volume is PairVolume);
    }

    // Handles the volume keys: moves the general volume to the next level, or switches the sound off or on.
    // As in Windows, volume up also ends muting.
    void VolumeKeyPressed(Keys key) => Guarded(() =>
    {
        if (key == Keys.VolumeMute) { SwitchMute(); return; }
        var up = key == Keys.VolumeUp;
        if (AudioDevices.GetDefault(Flow.Output) is not { } id) return;
        using var volume = OpenVolume(id);
        if (volume == null) return;
        var level = VolumeKeys.NextLevel(volume.Percent, up);
        volume.Percent = level;
        if (up && volume.Muted) volume.Muted = false;
        ShowVolumeBar(id, level, volume.Muted, volume is PairVolume);
    });

    // Windows calls this when a button on Bluetooth headphones changed the volume. The work is passed
    // on to the main thread: corrects the volume, and shows the bar instead of the Windows popup.
    void HeadphoneButtonPressed(int level)
    {
        _windowsPopup.HideForNow(); // first, because Windows is about to show it
        try
        {
            _menu.BeginInvoke(() => Guarded(() =>
            {
                if (AudioDevices.GetDefault(Flow.Output) is not { } id || id != _outputInUse) return;
                using var volume = DeviceVolume.Open(id);
                if (volume == null) return;
                volume.Percent = level;
                ShowVolumeBar(id, level, volume.Muted);
            }));
        }
        catch (InvalidOperationException) { } // the program is closing
    }

    // The user's choice, or until there is one, whether this is a Lenovo laptop with its own popup. Checked each
    // time, because Lenovo's software may start later than this program.
    bool ShowsMicrophone => _settings.ShowMicrophoneIcon ?? _lenovoPopup.Exists;

    // Windows calls this when the microphone in use was turned off or on, by a key on the keyboard or by any
    // program. On Lenovo laptops the key is handled by Lenovo's own software, so there is no key press to
    // catch; the result is what counts. The icon is shown on the main thread.
    void MicrophoneSwitched(bool off)
    {
        if (!ShowsMicrophone) return;
        _lenovoPopup.HideForNow(); // first, because it is about to appear
        try
        {
            _menu.BeginInvoke(() => Guarded(() =>
            {
                if (_menu.Visible) return; // the open menu already shows it
                _volumeBar ??= new VolumeBar();
                _volumeBar.ShowMicrophone(off);
            }));
        }
        catch (InvalidOperationException) { } // the program is closing
    }

    // Windows calls this when another microphone became the one in use. Lenovo's popup appears then too, a
    // moment later. No icon is shown instead, because the microphone was not turned off or on.
    void MicrophoneChosen()
    {
        if (ShowsMicrophone) _lenovoPopup.HideForNow();
    }

    // Shows the volume of the output in use on the screen for a moment, if the user wants the larger steps and bar.
    void ShowVolumeBar(string id, int percent, bool muted, bool both = false)
    {
        if (!_settings.UseVolumeSteps) return;
        if (id != _outputInUse) UpdateIcon(); // finds out what kind of device this is
        _volumeBar ??= new VolumeBar();
        _volumeBar.ShowVolume(_outputKind, percent, muted, both);
    }

    // Handles Alt+1 to Alt+9: the same devices, in the same order, as the numbers in the menu.
    void ChooseByNumber(int number)
    {
        _menu.Close();
        // Nothing happens if there are fewer devices than this number.
        if (Numbered(AudioDevices.List()).TryGetValue(number, out var device)) Choose(device);
    }

    // Decides which device gets which number, for the menu and for the Alt shortcuts.
    // Speakers and headphones always get 1 to 5 and microphones 6 to 9; any others have no number.
    // A hidden device never gets one, even while it is in use, so the other numbers don't shift.
    Dictionary<int, AudioDevice> Numbered(List<AudioDevice> devices)
    {
        var shown = devices.Where(_settings.IsShown).ToLookup(d => d.Flow);
        return shown[Flow.Output].Take(5).Select((device, i) => (Number: 1 + i, device))
            .Concat(shown[Flow.Input].Take(4).Select((device, i) => (Number: 6 + i, device)))
            .ToDictionary(x => x.Number, x => x.device);
    }

    // Everything about the devices that the menu shows, as one text.
    string Summary(List<AudioDevice> devices, string? output, string? input) =>
        string.Join("\n", devices.Select(d => $"{d.Id} {d.Name} {string.Join(",", Notes(d))} {_settings.IsShown(d)}")) + output + input + _second?.Id + _problem;

    // Rebuilds the lines of the menu.
    void FillMenu(List<AudioDevice> devices, string? output, string? input)
    {
        _menuShows = Summary(devices, output, input);
        var colors = new MenuColors(Theme.IsLight, Theme.GlassIsPossible);
        _menu.UseLook(colors);
        _menu.SuspendLayout();
        ClearMenu();
        if (_problem != null)
        {
            _menu.Items.Add(new WideItem(new MenuNote(_problem, _menu.Font, colors)));
            _menu.Items.Add(new ToolStripSeparator());
        }
        var numbers = Numbered(devices).ToDictionary(x => x.Value.Id, x => x.Key);
        AddSection("Speakers and headphones", devices, Flow.Output, output, numbers, colors);
        _menu.Items.Add(new ToolStripSeparator());
        AddSection("Microphones", devices, Flow.Input, input, numbers, colors);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Settings…", null, (_, _) => Guarded(() => OpenDevicesWindow()));
        _menu.Items.Add("Windows sound settings", null, (_, _) => Guarded(() =>
            Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true })?.Dispose()));
        _menu.Items.Add("Exit", null, (_, _) => ExitThread());
        // A little more height for the lines that can be clicked.
        var space = _menu.LogicalToDeviceUnits(3);
        foreach (var line in _menu.Items.OfType<ToolStripMenuItem>()) line.Padding = new Padding(line.Padding.Left, space, line.Padding.Right, space);
        _menu.ResumeLayout();
    }

    // Removes everything from the menu, including the sliders, which would otherwise keep
    // checking the volume while nobody can see them.
    void ClearMenu()
    {
        var old = _menu.Items.Cast<ToolStripItem>().ToList();
        _menu.Items.Clear();
        _menu.Numbers.Clear();
        old.ForEach(i => i.Dispose());
    }

    // Adds a heading, the volume of the device in use, and one line per device.
    // The device in use is highlighted.
    void AddSection(string title, List<AudioDevice> devices, Flow flow, string? current,
        Dictionary<string, int> numbers, MenuColors colors)
    {
        // Reserves room for the longest text that can appear on the right, so that the menu keeps its width when
        // the user chooses a level of the amplifier. The text itself isn't drawn.
        var longest = flow == Flow.Input ? "" : devices.Where(d => d.Flow == flow && EqualizerApo.Handles(d.Id))
            .Select(d => DeviceItem.Join(Notes(d, EqualizerApo.Gains[^1]))).MaxBy(text => text.Length) ?? "";
        _menu.Items.Add(new ToolStripMenuItem(title) { Enabled = false, ShortcutKeyDisplayString = longest });
        if (current != null && (flow == Flow.Output ? OpenVolume(current) : DeviceVolume.Open(current)) is { } volume)
            _menu.Items.Add(new WideItem(new VolumeSlider(volume, flow, colors)));
        DeviceItem? inUseLine = null;
        // The devices in use are always listed, even if the user hid them.
        foreach (var device in devices.Where(d => d.Flow == flow && (_settings.IsShown(d) || d.Id == current || d.Id == _second?.Id)))
        {
            var isSecond = device.Id == _second?.Id && device.Id != current;
            var hasNumber = numbers.TryGetValue(device.Id, out var number);
            var item = new DeviceItem((hasNumber ? $"{number}   " : "     ") + Escape(device.Name), _settings.KindOf(device))
            {
                Checked = device.Id == current || (isSecond && device.IsActive),
                Tag = flow
            };
            item.Show(Notes(device));
            item.Click += (_, _) => Guarded(() =>
            {
                if (flow == Flow.Output && Control.ModifierKeys == Keys.Control)
                {
                    SwitchSecond(device);
                    _menu.BeginInvoke(RefreshMenu); // after this click, because it replaces the line that was clicked
                }
                else Choose(device);
            });
            if (flow == Flow.Output && device.Id != current)
                item.ToolTipText = isSecond ? "Ctrl+click: stop playing here" : "Ctrl+click: play here at the same time";
            _menu.Items.Add(item);
            if (device.Id == current) inUseLine = item;
            // While two devices play, each has its own volume too, right below its name.
            if (_copy != null && (isSecond || (flow == Flow.Output && device.Id == current)) && DeviceVolume.Open(device.Id) is { } own)
                _menu.Items.Add(new WideItem(new VolumeSlider(own, flow, colors, device.Name)));
            if (hasNumber) _menu.Numbers[Keys.D0 + number] = item;
        }
        if (flow == Flow.Output && inUseLine != null && EqualizerApo.Handles(current!))
            AddTuning(devices.Find(d => d.Id == current)!, inUseLine, colors);
    }

    // Adds the amplifier and the equalizer for the device in use. Shown only if the user ticked it in the settings window.
    // "line" is the line of that device in the menu.
    void AddTuning(AudioDevice device, DeviceItem line, MenuColors colors)
    {
        Tuning tuning;
        try { tuning = EqualizerApo.Read(device.Id); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"Could not read the settings of the amplifier: {e.Message}");
            return; // the rest of the menu must keep working
        }
        _menu.Items.Add(new WideItem(new GainPicker(tuning.Gain, colors, gain =>
        {
            // If it fails, the menu is filled again, so that the problem appears at the top.
            if (!SetGain(device, gain)) { _menu.BeginInvoke(RefreshMenu); return false; }
            line.Show(Notes(device));
            // The open menu is up to date now, so the next check needn't fill it again.
            try { _menuShows = Summary(AudioDevices.List(), AudioDevices.GetDefault(Flow.Output), AudioDevices.GetDefault(Flow.Input)); }
            catch (COMException) { } // the sound system is busy; the menu is then filled again after all
            return true;
        })));
        _menu.Items.Add($"     Equalizer ({(tuning.IsFlat ? "off" : "on")})…", null, (_, _) => Guarded(() => OpenEqualizer(device)));
    }

    // Makes the sound of a device louder than normal, or normal again. Returns whether that worked.
    bool SetGain(AudioDevice device, int gain)
    {
        try
        {
            var tuning = EqualizerApo.Read(device.Id);
            tuning.Gain = gain;
            EqualizerApo.Save(device.Id, tuning);
            Log.Write($"Amplifier of '{device.Name}': {gain} dB");
            if (_amplifierProblem != null && _problem == _amplifierProblem) _problem = null; // an earlier failure is over
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"Could not change the amplifier: {e}");
            Report("The amplifier could not be changed. Wait a moment and try again. "
                + $"If it keeps failing, untick this device under Amplifier in Settings and tick it again. Details are in {Log.FilePath}");
            _amplifierProblem = _problem;
            return false;
        }
    }

    // Opens the equalizer for a device. One that is open for another device is closed first.
    void OpenEqualizer(AudioDevice device)
    {
        _equalizerWindow?.Close();
        Application.SetColorMode(Theme.IsLight ? SystemColorMode.Classic : SystemColorMode.Dark);
        var window = _equalizerWindow = new EqualizerWindow(device);
        window.FormClosed += (_, _) => { if (_equalizerWindow == window) _equalizerWindow = null; };
        window.Show();
        window.Activate();
    }

    // The notes on the right of a device's line: its status, and if it can be used now and has the amplifier, also "Am"
    // and "Eq". While the device is in use, its status is green, and so are "Am" and "Eq" if they are on: "Am" comes
    // with its level then, and "Eq" is on if a slider isn't at 0. "gain" is a level to show instead of the real one.
    List<(string Text, bool Green)> Notes(AudioDevice device, int? gain = null)
    {
        List<(string Text, bool Green)> notes = [];
        if (Status(device) is { Length: > 0 } status) notes.Add((status, true));
        // The microphone in use has a green circle, because most microphones have no status.
        if (device.Flow == Flow.Input && device.Id == AudioDevices.GetDefault(Flow.Input)) notes.Add(("●", true));
        if (device.Flow != Flow.Output || !device.IsActive || !EqualizerApo.Handles(device.Id)) return notes;
        try
        {
            var tuning = EqualizerApo.Read(device.Id);
            var level = gain ?? tuning.Gain;
            notes.Add(level > 0 ? ($"Am +{level} dB", true) : ("Am", false));
            notes.Add(("Eq", !tuning.IsFlat));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // being changed right now; the menu looks again soon
        return notes;
    }

    // The status of a device in a few words.
    string Status(AudioDevice device)
    {
        // While two devices play the same sound, both lines say so. Others can be connected too, without being used.
        if (_second != null && device.Flow == Flow.Output)
        {
            var isFirst = device.Id == AudioDevices.GetDefault(Flow.Output);
            if (device.Id == _second.Id && !isFirst) return device.IsActive ? "also in use" : "waiting for it";
            if (isFirst && _copy != null) return "in use";
        }
        if (device.IsActive) return device.IsBluetooth ? "connected" : "";
        if (_waiting.TryGetValue(device.Flow, out var w) && w.Device.Key == device.Key)
            return w.GaveUpTrying ? "waiting for it" : "connecting…";
        return device.StatusText;
    }

    // The "&" sign has a special meaning in menus, so it is doubled to be shown as is.
    static string Escape(string name) => name.Replace("&", "&&");

    // The options that the settings window shows as tick boxes. The window saves them.
    List<WindowOption> Options() =>
    [
        new(() => "Start with Windows", () => Autostart.IsOn, () => Autostart.Set(!Autostart.IsOn)),
        new(() => "Alt+1 to Alt+9 and Alt+~ (mute) in all programs"
                + (_hotKeys?.Taken.Count > 0 ? $"  (used by another program: {string.Join(", ", _hotKeys.Taken)})" : ""),
            () => _hotKeys != null, SwitchHotKeys),
        new(() => "Volume keys and headphone buttons in larger steps (0, 10, 20 … 100%)"
                + (_volumeKeys?.Taken == true ? "  (used by another program)" : ""),
            () => _volumeKeys != null, SwitchVolumeKeys),
        new(() => "Show an icon on the screen when the microphone is turned off or on (hides the Lenovo popup)", () => ShowsMicrophone,
            () => _settings.ShowMicrophoneIcon = !ShowsMicrophone),
        new(() => "Stay silent when Bluetooth headphones or speakers disconnect", () => _settings.StaySilent, SwitchStaySilent)
    ];

    // Turns the key combinations on or off.
    void SwitchHotKeys()
    {
        _settings.UseHotKeys = _hotKeys == null;
        _hotKeys?.Dispose();
        _hotKeys = _settings.UseHotKeys ? new HotKeys(HotKeyPressed) : null;
    }

    // Turns the larger steps of the volume keys and headphone buttons on or off.
    void SwitchVolumeKeys()
    {
        _settings.UseVolumeSteps = _volumeKeys == null;
        _volumeKeys?.Dispose();
        _volumeKeys = _settings.UseVolumeSteps ? new VolumeKeys(VolumeKeyPressed) : null;
    }

    // Turns staying silent after a disconnection on or off. Turning it off also ends a silence.
    void SwitchStaySilent()
    {
        _settings.StaySilent = !_settings.StaySilent;
        if (_settings.StaySilent) _drop.Check(DateTime.UtcNow);
        else
        {
            _drop.End();
            StopWaitingForDropped();
            UpdateIcon();
        }
    }

    // Opens the settings window, or brings it to the front. "place" is where an earlier one was, if it replaces that.
    void OpenDevicesWindow(Rectangle? place = null)
    {
        if (_devicesWindow == null)
        {
            // Light or dark, like the menu. Asked each time, because the user may have changed it.
            Application.SetColorMode(Theme.IsLight ? SystemColorMode.Classic : SystemColorMode.Dark);
            _devicesWindow = new DevicesWindow(_settings, () => { _outputInUse = null; UpdateIcon(); }, _pcVolume.Refresh, ChangeLook, StartAgain, Options());
            _devicesWindow.FormClosed += (_, _) => _devicesWindow = null; // lets its memory be reused
            // Placed before it appears, so that it doesn't jump. A place on a screen that is gone doesn't count.
            if (place is { } p && Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(p)))
                (_devicesWindow.StartPosition, _devicesWindow.Bounds, _devicesWindow.Opacity) = (FormStartPosition.Manual, p, 0);
            else place = null;
        }
        else place = null;
        _devicesWindow.ShowDevices();
        // On a screen with another scaling, Windows changes the size just after the window has appeared. It stays
        // invisible until that is over and the size has been put right.
        if (place is { } wanted && _devicesWindow is { } window)
            window.BeginInvoke(() =>
            {
                if (window.Bounds != wanted) window.Bounds = wanted;
                window.Opacity = 1;
            });
    }

    // Starts a fresh copy of the program, with the settings window in the same place if it is open, and ends this
    // one. Needed after the sound service of Windows was restarted, because everything this copy asked it to report
    // is forgotten then.
    void StartAgain()
    {
        var place = _devicesWindow is not { } window ? "" : window.WindowState == FormWindowState.Normal ? Text(window.Bounds) : Text(window.RestoreBounds);
        static string Text(Rectangle r) => $" {r.X} {r.Y} {r.Width} {r.Height}";
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"{Program.AfterCommand} {Environment.ProcessId}{place}") { UseShellExecute = false })?.Dispose();
        ExitThread();
    }

    // Applies the user's choice of light or dark. An open window can't change its colours completely, so the settings
    // window is opened again in the same place, after the click has been handled.
    void ChangeLook()
    {
        Theme.Choice = _settings.Look;
        _menu.BeginInvoke(() => Guarded(() =>
        {
            if (_devicesWindow is not { } old) return;
            var place = old.Bounds;
            old.Close();
            OpenDevicesWindow(place);
            _devicesWindow!.FocusLook();
        }));
    }

    // ---- Switching ----

    static Flow Other(Flow flow) => flow == Flow.Output ? Flow.Input : Flow.Output;

    // Called when the user chooses a device: switch now, or connect first and switch later.
    void Choose(AudioDevice device)
    {
        // A new choice replaces an earlier one that was still waiting. It also means the
        // other section must no longer put back the default it remembered for this kind.
        _problem = null;
        _waiting.Remove(device.Flow);
        if (_waiting.TryGetValue(Other(device.Flow), out var other)) other.OtherDefaults.Clear();
        if (device.Flow == Flow.Output) SetSecond(null); // a normal click means: only this one

        if (AudioDevices.GetState(device.Id) == DeviceState.Active) SwitchTo(device);
        else
        {
            var waiting = new Waiting(device);
            _waiting[device.Flow] = waiting;
            _timer.Interval = 1000;
            if (device.IsBluetooth) TryConnect(waiting);
            else waiting.GaveUpTrying = true; // a wired device can't be connected by software; wait until it is plugged in
            _timer.Start();
            RememberOtherDefaults(waiting); // connecting takes longer than this, so it is asked first
        }
        UpdateIcon();
    }

    // Called when the user Ctrl+clicks a speaker or headphones: plays the same sound there too, or stops that.
    void SwitchSecond(AudioDevice device)
    {
        if (device.Id == AudioDevices.GetDefault(Flow.Output)) return; // it already plays there
        _problem = null;
        if (device.Id == _second?.Id) { SetSecond(null); return; }
        SetSecond(device);
        if (AudioDevices.GetState(device.Id) != DeviceState.Active && device.IsBluetooth) ConnectSecond(device);
    }

    void SetSecond(AudioDevice? device)
    {
        (_second, _secondIsNew, _copyFailures) = (device, true, 0);
        _drop.Second = device?.Id;
        _tooltipRead = default;
        UpdateCopy();
    }

    // Asks a second device to connect, once. It is used whenever it becomes available.
    async void ConnectSecond(AudioDevice device)
    {
        try
        {
            if (await Task.Run(() => AudioDevices.Connect(device)) == ConnectResult.BluetoothOff)
                Report($"Bluetooth is off. Turn it on to connect {device.Name}.");
        }
        catch (Exception e) { Log.Write(e.ToString()); } // it can still be connected by hand
    }

    // Starts or stops copying the sound to the second device, depending on what is available now.
    void UpdateCopy()
    {
        var from = AudioDevices.GetDefault(Flow.Output);
        // If Windows itself plays to the second device, for example because the first one disconnected, there is nothing to copy.
        var wanted = _second != null && from != null && from != _second.Id && AudioDevices.GetState(_second.Id) == DeviceState.Active;
        if (_copy != null && (!wanted || _copy.HasEnded || _copy.From != from || _copy.To != _second!.Id))
        {
            var soon = Environment.TickCount64 - _copyTriedAt < 3000;
            _copyFailures = _copy.HasEnded && soon ? _copyFailures + 1 : 0;
            _copy.Dispose();
            Log.Write($"Copying the sound to a second device ended; it ran out of sound {_copy.Gaps} times");
            _copy = null;
            UpdateIcon();
        }
        if (!wanted || _copy != null) return;

        // Windows may need a moment, for example while a device is disconnecting, so it is tried a few times.
        if (_copyFailures >= 5)
        {
            Report($"The sound could not be played on {_second!.Name} too. Another program may be using it alone. Ctrl+click it to try again.");
            SetSecond(null);
            return;
        }
        if (_copyFailures > 0 && Environment.TickCount64 - _copyTriedAt < 1900) { _copyRetry.Start(); return; }
        _copyTriedAt = Environment.TickCount64;
        if (_secondIsNew) SetStartVolume(_second!);
        if (_secondIsNew) _balance = new();
        _secondIsNew = false;
        _copy = new SoundCopy(from!, _second!.Id, () => _pcVolume.StrengthOn(from!), ReportChange);
        Log.Write($"The sound is also played on '{_second.Name}'");
        UpdateIcon();
    }

    // Makes a device the one in use. Returns whether Windows accepted it.
    bool SwitchTo(AudioDevice device, bool keepVolume = false)
    {
        var ok = AudioDevices.SetDefault(device.Id);
        if (ok && device.Flow == Flow.Output)
        {
            if (!keepVolume) SetStartVolume(device);
            if (_settings.StaySilent) _drop.Chosen(device.Id);
            ReleaseSoon();
        }
        Log.Write($"Switch {device.Flow} to '{device.Name}': {(ok ? "done" : "refused by Windows")}");
        if (!ok) Report($"Windows did not allow switching to {device.Name}. Try again, or use Windows sound settings.");
        _tooltipRead = default;
        return ok;
    }

    // Choosing a speaker or headphones always turns its sound on at the volume from the settings,
    // also when it is the one already in use.
    void SetStartVolume(AudioDevice device)
    {
        try
        {
            using var volume = DeviceVolume.Open(device.Id);
            if (volume == null) return;
            volume.Percent = _settings.StartVolumeOf(device); // before unmuting, so the old volume is never heard
            volume.Muted = false;
        }
        catch (COMException e) { Log.Write($"Could not set the volume of '{device.Name}': {e.Message}"); }
    }

    // Sends the connection request in the background, because the driver can take seconds to answer.
    async void TryConnect(Waiting waiting)
    {
        waiting.Busy = true;
        try
        {
            var result = await Task.Run(() => AudioDevices.Connect(waiting.Device));
            // While Bluetooth is off, tries aren't used up; it's checked again until it's on.
            if (result != ConnectResult.BluetoothOff)
            {
                waiting.Tries++;
                if (waiting.ToldBluetoothOff && IsCurrent(waiting)) _problem = null; // it is on again
                waiting.ToldBluetoothOff = false;
            }
            else if (!waiting.ToldBluetoothOff && IsCurrent(waiting))
            {
                waiting.ToldBluetoothOff = true;
                Report($"Bluetooth is off. Turn it on to connect {waiting.Device.Name}.");
            }
        }
        catch (Exception e)
        {
            waiting.Tries++;
            Log.Write(e.ToString());
        }
        finally
        {
            waiting.LastTry = DateTime.UtcNow;
            waiting.Busy = false;
        }
    }

    // Whether the user is still waiting for this device, and hasn't chosen another one since.
    bool IsCurrent(Waiting waiting) => _waiting.GetValueOrDefault(waiting.Device.Flow) == waiting;

    // Runs when Windows reports a change, and every second while connecting.
    void CheckWaiting()
    {
        foreach (var w in _waiting.Values.ToList())
        {
            var active = AudioDevices.GetState(w.Device.Id) == DeviceState.Active;
            if (active && w.ConnectedAt == null)
            {
                // It has just connected: use it.
                w.ConnectedAt = DateTime.UtcNow;
                _problem = null;
                Log.Write($"'{w.Device.Name}' became available {(w.ConnectedAt - w.Chosen).Value.TotalMilliseconds:0} ms after it was chosen");
                if (!SwitchTo(w.Device, w.Dropped)) { _waiting.Remove(w.Device.Flow); continue; }
                RestoreOtherDefaults(w);
            }
            else if (active)
            {
                // Windows may change defaults by itself shortly after a device connects,
                // so the choice is protected for a few seconds.
                if (Enum.GetValues<Role>().Any(r => AudioDevices.GetDefault(w.Device.Flow, r) != w.Device.Id))
                    AudioDevices.SetDefault(w.Device.Id);
                RestoreOtherDefaults(w);
                if (DateTime.UtcNow - w.ConnectedAt > SettleTime) _waiting.Remove(w.Device.Flow);
            }
            else
            {
                w.ConnectedAt = null; // not connected yet, or the connection dropped straight away
                if (w.Busy || w.GaveUpTrying || DateTime.UtcNow - w.LastTry < AttemptGap) continue;
                if (w.Tries < Attempts) TryConnect(w);
                else
                {
                    w.GaveUpTrying = true;
                    Report($"{w.Device.Name} did not answer. Check that it is on and nearby, then click it again.");
                }
            }
        }
        // Once it has stopped asking, there is nothing to do until Windows reports the device.
        // Without those reports it has to keep checking.
        _timer.Enabled = _waiting.Values.Any(w => !w.GaveUpTrying || w.ConnectedAt != null) || (_watcher == null && _waiting.Count > 0);
        // While Bluetooth is off, checking less often is enough.
        _timer.Interval = _waiting.Values.All(w => w.ToldBluetoothOff && w.ConnectedAt == null) ? 12000 : 1000;
        UpdateIcon();
    }

    // Notes the defaults of the other kind, so that choosing headphones won't also
    // move the microphone to them (which would lower the sound quality).
    void RememberOtherDefaults(Waiting w)
    {
        var other = Other(w.Device.Flow);
        if (_waiting.ContainsKey(other)) // the user chose that one separately
        {
            w.OtherDefaults.Clear();
            return;
        }
        // A default on the awaited gadget itself was set by Windows, not by the user, so it doesn't count.
        var gadget = GadgetIds(w, other);
        foreach (var role in Enum.GetValues<Role>())
            if (AudioDevices.GetDefault(other, role) is { } id && !gadget.Contains(id)) w.OtherDefaults[role] = id;
    }

    // The IDs of the awaited gadget's own devices of one kind.
    static HashSet<string> GadgetIds(Waiting w, Flow flow) => AudioDevices.List()
        .Where(d => d.Flow == flow && d.IsBluetooth && d.Container == w.Device.Container).Select(d => d.Id).ToHashSet();

    // Undoes a change Windows made to the other kind, but only if it moved to this same gadget.
    void RestoreOtherDefaults(Waiting w)
    {
        var other = Other(w.Device.Flow);
        if (_waiting.ContainsKey(other) || w.OtherDefaults.Count == 0) return;
        var changed = w.OtherDefaults.Where(p => AudioDevices.GetDefault(other, p.Key) != p.Value).ToList();
        if (changed.Count == 0) return;

        var gadget = GadgetIds(w, other);
        foreach (var (role, id) in changed)
            if (gadget.Contains(AudioDevices.GetDefault(other, role) ?? "") && AudioDevices.GetState(id) == DeviceState.Active)
                AudioDevices.SetDefault(id, role);
    }

    // ---- Tray icon ----

    // Redraws the icon only when its look must change.
    void UpdateIcon()
    {
        // If the sound system doesn't answer, the current icon stays until the next check.
        try
        {
            var current = AudioDevices.GetDefault(Flow.Output);
            if (current != _outputInUse)
            {
                var device = AudioDevices.List().FirstOrDefault(d => d.Id == current);
                _outputKind = device == null ? DeviceKind.Speaker : _settings.KindOf(device);
                _outputInUse = current;
            }
            (_soundOff, _volumeStep) = _soundVolume.Read(current);
            _microphoneOff = _micVolume.Read(AudioDevices.GetDefault(Flow.Input)).Muted;
        }
        catch (COMException) { }

        // While a chosen device is awaited, the icon shows that one instead of the one in use.
        var awaited = _waiting.Values.Where(w => w.ConnectedAt == null).OrderBy(w => w.Device.Flow).FirstOrDefault();
        var status = awaited != null ? (awaited is { GaveUpTrying: true, Dropped: false, Device.IsBluetooth: true } ? IconStatus.NoAnswer : IconStatus.Connecting)
            : _outputInUse == null ? IconStatus.NoDevice : IconStatus.InUse;
        var kind = awaited?.Device.Flow == Flow.Output ? _settings.KindOf(awaited.Device) : _outputKind;

        var look = new IconLook(kind, status, SystemInformation.SmallIconSize.Width) { MicrophoneOff = _microphoneOff };
        if (status == IconStatus.InUse) look = look with { SoundOff = _soundOff, VolumeStep = _volumeStep, TwoDevices = _copy != null };
        if (look == _iconShown) return;
        _iconShown = look;
        var old = _tray.Icon;
        _tray.Icon = Theme.CreateIcon(look);
        old?.Dispose();
    }

    // Shows the devices in use when the mouse rests on the icon; reads them at most every 2 seconds.
    void UpdateTooltip()
    {
        if (DateTime.UtcNow - _tooltipRead < TimeSpan.FromSeconds(2)) return;
        _tooltipRead = DateTime.UtcNow;
        var devices = AudioDevices.List();
        // Windows limits the length of this text, so names are shortened, more so if there are three.
        var longest = _copy == null ? 45 : 28;
        string Short(string name) => name.Length > longest ? name[..(longest - 1)] + "…" : name;
        string NameOf(Flow flow)
        {
            var id = AudioDevices.GetDefault(flow);
            return Short(devices.FirstOrDefault(d => d.Id == id)?.Name ?? "none");
        }
        var second = _copy == null ? "" : $" + {Short(_second!.Name)}";
        _tray.Text = $"Sound{(_soundOff ? " (off)" : "")}: {NameOf(Flow.Output)}{second}\nMicrophone{(_microphoneOff ? " (off)" : "")}: {NameOf(Flow.Input)}";
    }

    // Cleans up when the user chooses Exit.
    protected override void ExitThreadCore()
    {
        _equalizerWindow?.Close(); // saves a change made a moment ago
        _openSignal.Unregister(null);
        _timer.Stop();
        _menuRefresh.Stop();
        _watcher?.Dispose();
        _copyRetry.Stop();
        _copy?.Dispose();
        _pcVolume.Dispose();
        _soundVolume.Dispose();
        _micVolume.Dispose();
        _hotKeys?.Dispose();
        _volumeKeys?.Dispose();
        _volumeBar?.Dispose();
        _windowsPopup.Dispose();
        _lenovoPopup.Dispose();
        _release.Stop();
        _drop.End(); // no device may stay muted when nothing is left to turn it on again
        _tray.Visible = false; // otherwise a dead icon lingers in the tray
        _tray.Dispose();
        base.ExitThreadCore();
    }
}
