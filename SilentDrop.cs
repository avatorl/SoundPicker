// Keeps the PC silent when Bluetooth headphones or speakers disconnect by themselves, for example
// because of an empty battery. Windows then always moves the sound to another device, and this can't
// be prevented, so that other device is muted at once. Microphones are never touched.

using System.Runtime.InteropServices;

namespace SoundPicker;

// What was found: nothing special, a Bluetooth device in use has disconnected, or the user has
// picked another device in Windows while it was silent.
public enum DropEvent { Nothing, Disconnected, OtherChosen }

// "remember" receives the IDs of the devices that are muted now, to be saved in case the PC is
// switched off before their sound is turned on again.
public class SilentDrop(Action<List<string>> remember)
{
    // Windows may report the new device before it reports that the old one is gone.
    static readonly TimeSpan LateReport = TimeSpan.FromSeconds(2);
    // Windows may change the device more than once after a disconnection. Later changes are the user's.
    static readonly TimeSpan WindowsDecides = TimeSpan.FromSeconds(5);

    // A Bluetooth device in use, all outputs of the same gadget (music and call quality), and
    // the purposes it was used for.
    record Watched(AudioDevice Device, HashSet<string> Gadget, List<Role> Roles);

    Watched? _inUse;      // nothing if the device in use isn't a Bluetooth one
    Watched? _previous;   // the one used just before
    DateTime _changedAt;
    string? _seen;        // the output that was in use at the last check
    Watched? _dropped;    // set while the PC is kept silent
    DateTime _droppedAt;
    string? _replacement; // the device that Windows chose instead
    readonly List<string> _muted = [];

    // The device that disconnected, while the PC is kept silent.
    public AudioDevice? Dropped => _dropped?.Device;

    // The second device, on which the user wants to hear the same sound. It is never muted.
    public string? Second { get; set; }

    // Called each time Windows reports a change. Muting comes first, so that as little as possible is heard.
    public DropEvent Check(DateTime now)
    {
        var current = DefaultOutput(Role.Console);
        if (_dropped != null) return CheckWhileSilent(_dropped, current, now);

        var gone = _inUse != null && !IsActive(_inUse.Device.Id) ? _inUse
            : _previous != null && now - _changedAt <= LateReport && !IsActive(_previous.Device.Id) ? _previous : null;
        if (gone != null)
        {
            (_dropped, _droppedAt, _replacement) = (gone, now, current);
            Silence(gone);
            return DropEvent.Disconnected;
        }
        if (current != _seen)
        {
            (_previous, _changedAt) = (_inUse, now);
            Watch(current);
        }
        return DropEvent.Nothing;
    }

    DropEvent CheckWhileSilent(Watched dropped, string? current, DateTime now)
    {
        if (current == dropped.Device.Id) return DropEvent.Nothing; // it is back; the caller switches to it
        if (now - _droppedAt <= WindowsDecides || (_replacement != null && !IsActive(_replacement)))
        {
            _replacement = current;
            Silence(dropped);
            return DropEvent.Nothing;
        }
        if (current == _replacement) return DropEvent.Nothing;
        MoveTo(current);
        return DropEvent.OtherChosen;
    }

    // Called when the sound was moved to a device on purpose: ends the silence and follows that device.
    public void Chosen(string id)
    {
        _previous = null;
        MoveTo(id);
    }

    // Ends the silence. The device that is used now can be heard at once. Others stay muted until
    // Release is called: programs need a moment to move their sound, which would be heard as a short burst.
    void MoveTo(string? id)
    {
        _dropped = null;
        if (id != null && _muted.Remove(id))
        {
            Unmute(id);
            remember(_muted);
        }
        Watch(id);
    }

    // Whether devices are still muted although the silence has ended.
    public bool MustRelease => _dropped == null && _muted.Count > 0;

    // Turns their sound on again, unless another disconnection has started a new silence.
    public void Release()
    {
        if (MustRelease) End();
    }

    // Ends the silence and turns the sound of all muted devices on again at once.
    public void End()
    {
        _dropped = null;
        if (_muted.Count == 0) return;
        foreach (var id in _muted) Unmute(id);
        _muted.Clear();
        remember(_muted);
    }

    // Mutes the devices that Windows uses instead. The gadget's own outputs are left alone: during
    // a call, a headset may only change from its music output to its call output.
    void Silence(Watched dropped)
    {
        var before = _muted.Count;
        foreach (var id in dropped.Roles.Select(DefaultOutput).Distinct())
            if (id != null && id != Second && !dropped.Gadget.Contains(id) && !_muted.Contains(id) && Mute(id)) _muted.Add(id);
        if (_muted.Count > before) remember(_muted);
    }

    // Follows the device in use, if it is a Bluetooth one.
    void Watch(string? id)
    {
        _seen = id;
        _inUse = null;
        if (id == null) return;
        var devices = Outputs();
        if (devices.FirstOrDefault(d => d.Id == id) is not { IsBluetooth: true } device) return;
        var gadget = devices.Where(d => d.IsBluetooth && d.Container == device.Container).Select(d => d.Id).ToHashSet();
        _inUse = new(device, gadget, Enum.GetValues<Role>().Where(r => DefaultOutput(r) == id).ToList());
    }

    // The questions and requests to Windows. They can be replaced, so that everything above can be
    // tested without real devices.
    protected virtual string? DefaultOutput(Role role) => AudioDevices.GetDefault(Flow.Output, role);
    protected virtual bool IsActive(string id) => AudioDevices.GetState(id) == DeviceState.Active;
    protected virtual List<AudioDevice> Outputs() => AudioDevices.List().Where(d => d.Flow == Flow.Output).ToList();

    // Returns whether the sound was on. If the user had already turned it off, it must stay off later.
    protected virtual bool Mute(string id)
    {
        using var volume = DeviceVolume.Open(id);
        if (volume == null || volume.Muted) return false;
        volume.Muted = true;
        return true;
    }

    protected virtual void Unmute(string id)
    {
        try
        {
            using var volume = DeviceVolume.Open(id);
            if (volume != null) volume.Muted = false;
        }
        catch (COMException e) { Log.Write($"Could not turn the sound of a device on again: {e.Message}"); }
    }

    // Turns on the sound of devices that were still muted when the program or the PC was last closed.
    public void EndEarlier(IEnumerable<string> ids)
    {
        _muted.AddRange(ids);
        End();
    }
}
