// Reads, changes and follows the volume of a sound device.

using System.Runtime.InteropServices;

namespace SoundPicker;

// Reads and changes the volume of one device.
public class DeviceVolume : IDisposable, IAudioEndpointVolumeCallback
{
    readonly IAudioEndpointVolume _volume;
    Guid _source = Guid.Empty; // Windows lets a program sign its changes; not needed here
    Action? _changed; // called when the state below changes; nothing if nobody is watching
    Func<bool>? _stepsWanted; // whether presses of headphone buttons should be corrected
    Action<int>? _correct; // receives the level that a press should lead to
    HeadphoneSteps? _steps;
    (bool Muted, int Step) _last;

    DeviceVolume(IAudioEndpointVolume volume) => _volume = volume;

    // Asks Windows for the volume control of a device; returns nothing if it has none.
    public static DeviceVolume? Open(string id) =>
        AudioDevices.Activate<IAudioEndpointVolume>(id) is { } volume ? new(volume) : null;

    // Receives every change of the volume, from 0 to 1, and 0 while muted. Works only together with
    // "Watch", and is called on one of Windows' own threads as well. PcVolume.cs uses it.
    public Action<float>? Moved { get; set; }

    // Receives whether the device is muted, each time any program switches that. The same rules apply.
    public Action<bool>? MuteSwitched { get; set; }

    // Volume from 0 to 100, on the same scale that Windows shows.
    public int Percent
    {
        get { _volume.GetMasterVolumeLevelScalar(out var level); return (int)Math.Round(level * 100); }
        set => _volume.SetMasterVolumeLevelScalar(Math.Clamp(value, 0, 100) / 100f, ref _source);
    }

    public bool Muted
    {
        get { _volume.GetMute(out var muted); return muted; }
        set => _volume.SetMute(value, ref _source);
    }

    // Whether the device is muted, and its volume in steps of 10%, from 0 to 10.
    public (bool Muted, int Step) State => (Muted, StepOf(Percent / 100f));
    static int StepOf(float level) => (int)Math.Round(level * 10);

    // Calls "changed" when that state changes, by any program. It is called on
    // one of Windows' own threads and must return at once. The same goes for "correct", which is
    // called when a button on Bluetooth headphones was pressed and "stepsWanted" says yes.
    public void Watch(Action changed, Func<bool>? stepsWanted = null, Action<int>? correct = null)
    {
        _last = State;
        (_stepsWanted, _correct, _steps) = (stepsWanted, correct, new HeadphoneSteps(Percent));
        _changed = changed;
        Marshal.ThrowExceptionForHR(_volume.RegisterControlChangeNotify(this));
    }

    // Windows also reports every small volume change; only full steps are passed on to "changed".
    void IAudioEndpointVolumeCallback.OnNotify(IntPtr details)
    {
        // The details start with a 16-byte ID, then whether it is muted, then the volume from 0 to 1.
        var level = BitConverter.Int32BitsToSingle(Marshal.ReadInt32(details, 20));
        Moved?.Invoke(Marshal.ReadInt32(details, 16) != 0 ? 0 : level);
        if (_correct != null)
        {
            var fromBluetooth = Marshal.PtrToStructure<Guid>(details) == HeadphoneSteps.Bluetooth;
            if (_steps!.Read(level * 100, fromBluetooth, _stepsWanted!(), Environment.TickCount64) is { } better) _correct(better);
        }
        (bool Muted, int Step) now = (Marshal.ReadInt32(details, 16) != 0, StepOf(level));
        if (now == _last) return;
        var switched = now.Muted != _last.Muted;
        _last = now;
        if (switched) MuteSwitched?.Invoke(now.Muted);
        _changed?.Invoke();
    }

    public void Dispose()
    {
        if (_changed != null) _volume.UnregisterControlChangeNotify(this);
        Marshal.ReleaseComObject(_volume);
    }
}

// Follows the volume of the device in use, also when another device is chosen.
public class VolumeWatch(Action changed, Func<bool>? stepsWanted = null, Action<int>? correct = null,
    Action<bool>? muteSwitched = null) : IDisposable
{
    string? _id;
    DeviceVolume? _volume;

    // Returns the state of the given device, and watches that one from now on.
    public (bool Muted, int Step) Read(string? id)
    {
        if (id != _id)
        {
            Dispose();
            _volume = id == null ? null : DeviceVolume.Open(id);
            if (_volume != null) _volume.MuteSwitched = muteSwitched;
            _volume?.Watch(changed, stepsWanted, correct);
            _id = id;
        }
        return _volume?.State ?? (false, 10);
    }

    public void Dispose()
    {
        _volume?.Dispose();
        (_volume, _id) = (null, null);
    }
}
