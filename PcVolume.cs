// Makes the volume work on Bluetooth speakers that ignore it. Windows leaves the volume to such
// speakers and sends them the sound at full strength. If they don't act on it, everything above
// 0% is equally loud. For the devices the user marked, this file lowers the sound of each program
// on the PC instead, so that it follows the normal volume of the device. Other devices are never touched.

using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace SoundPicker;

// Follows all marked devices that are connected. "marked" returns their keys, and "unmarked" those of
// devices that were marked earlier. Windows remembers the strength of each program, also of programs that
// are closed, so on unmarked devices every program must get its full sound back when it next plays.
// Both are called on other threads, so the lists they return must not be changed afterwards.
public class PcVolume(Func<List<string>> marked, Func<List<string>> unmarked) : IDisposable
{
    readonly Lock _gate = new();
    readonly ConcurrentDictionary<string, PcVolumeFollower> _followed = []; // by device ID
    int _requested; // 1 while a check is waiting to run
    bool _closed;

    // Checks which devices must be followed now. Returns at once; the work is done in the background,
    // where Windows also requires it to be: it doesn't report new sounds to the thread of a window.
    public void Refresh()
    {
        if (Interlocked.Exchange(ref _requested, 1) == 0) Task.Run(Update);
    }

    // How much the sound of programs on a device is lowered now: 1 is not at all, 0 is silent.
    // Can be asked from any thread, and answers at once.
    public float StrengthOn(string id) => _followed.TryGetValue(id, out var follower) ? follower.Strength : 1;

    void Update()
    {
        lock (_gate)
        {
            Interlocked.Exchange(ref _requested, 0);
            var (keys, earlier) = (marked(), unmarked());
            if (_closed || (keys.Count == 0 && earlier.Count == 0 && _followed.Count == 0)) return;
            try
            {
                var wanted = AudioDevices.List().Where(d => d is { Flow: Flow.Output, IsBluetooth: true, IsActive: true }
                    && (keys.Contains(d.Key) || earlier.Contains(d.Key))).ToList();

                // Stops following devices that disconnected.
                foreach (var id in _followed.Keys.Where(id => wanted.All(d => d.Id != id)).ToList())
                {
                    _followed.TryRemove(id, out var follower);
                    follower!.Dispose();
                }
                foreach (var device in wanted)
                {
                    var full = !keys.Contains(device.Key);
                    if (_followed.TryGetValue(device.Id, out var known)) { known.SetFull(full); continue; }
                    if (PcVolumeFollower.Start(device.Id, full) is not { } follower) continue;
                    _followed[device.Id] = follower;
                    if (!full) Log.Write($"The PC now controls the volume of '{device.Name}'");
                }
            }
            // A device can disappear halfway. Windows then reports that, which leads to a new check.
            catch (Exception e) when (e is COMException or InvalidCastException) { Log.Write($"Could not control the volume on the PC: {e.Message}"); }
        }
    }

    // Programs that are playing stay as quiet as they are; full strength could be a very loud surprise.
    public void Dispose()
    {
        lock (_gate)
        {
            _closed = true;
            foreach (var follower in _followed.Values) follower.Dispose();
            _followed.Clear();
        }
    }
}

// Keeps the sound of every program on one device in step with the volume of that device.
// It uses the strength of each program's left and right channel, which is separate from the
// sliders in the Windows volume mixer, so the user's own settings there are kept.
public class PcVolumeFollower : IAudioSessionNotification, IDisposable
{
    readonly string _id;
    readonly DeviceVolume _volume;
    readonly IAudioSessionManager2 _manager; // kept, because Windows reports new sounds only while it exists
    readonly Lock _gate = new();
    volatile float _strength;
    volatile bool _full; // the user removed the mark: every program gets its full sound back
    int _requested; // 1 while a change is waiting to be applied
    volatile bool _closed;

    PcVolumeFollower(string id, DeviceVolume volume, IAudioSessionManager2 manager) => (_id, _volume, _manager) = (id, volume, manager);

    // Starts following a device. Returns nothing if it is gone or has no volume.
    public static PcVolumeFollower? Start(string id, bool full = false)
    {
        if (DeviceVolume.Open(id) is not { } volume) return null;
        if (AudioDevices.Activate<IAudioSessionManager2>(id) is not { } manager) { volume.Dispose(); return null; }
        var follower = new PcVolumeFollower(id, volume, manager) { _full = full };
        try
        {
            volume.Moved = follower.VolumeMoved;
            volume.Watch(() => { });
            follower._strength = StrengthOf(volume.Muted ? 0 : volume.Percent / 100f);
            manager.RegisterSessionNotification(follower);
            // Windows starts reporting new sounds only after the list has been read once.
            manager.GetSessionEnumerator(out var sessions);
            sessions.GetCount(out _);
            AudioDevices.Free(sessions);
            follower.Apply();
            return follower;
        }
        catch { follower.Dispose(); throw; }
    }

    // Turns the volume (0 to 1) into the strength of the sound. Hearing isn't linear: half the
    // strength sounds much louder than half as loud. This curve is close to the one Windows uses.
    static float StrengthOf(float level) => MathF.Pow(Math.Clamp(level, 0, 1), 1.7f);

    // Called on one of Windows' own threads, which must not be kept waiting. While a slider is
    // dragged, changes that come faster than they can be applied are handled as one.
    void VolumeMoved(float level)
    {
        _strength = StrengthOf(level);
        if (Interlocked.Exchange(ref _requested, 1) == 0) Task.Run(() =>
        {
            Interlocked.Exchange(ref _requested, 0);
            try { Apply(); }
            catch (Exception e) when (e is COMException or InvalidCastException) { } // the device has just disconnected
        });
    }

    // Called by Windows when a program starts to use the device, normally before it is heard.
    void IAudioSessionNotification.OnSessionCreated(object session)
    {
        if (!_closed) SetStrength(session, Strength);
    }

    // The strength that programs on this device have now.
    public float Strength => _full ? 1 : _strength;

    // Switches between following the volume and giving all programs their full sound.
    public void SetFull(bool full)
    {
        if (_full == full) return;
        _full = full;
        Apply();
    }

    void Apply()
    {
        lock (_gate)
            if (!_closed) SetAll(Strength);
    }

    // Asks Windows for all programs that use the device and sets the strength of each. A list
    // requested earlier doesn't include programs that started since, so a new one is made each time.
    void SetAll(float strength)
    {
        if (AudioDevices.Activate<IAudioSessionManager2>(_id) is not { } manager) return;
        manager.GetSessionEnumerator(out var sessions);
        sessions.GetCount(out var count);
        for (var i = 0; i < count; i++)
        {
            if (sessions.GetSession(i, out var session) != 0 || session == null) continue; // it has just ended
            SetStrength(session, strength);
            AudioDevices.Free(session);
        }
        AudioDevices.Free(sessions);
        AudioDevices.Free(manager);
    }

    // Sets all channels (left, right and so on) of one program. One that has just closed is skipped.
    static void SetStrength(object session, float strength)
    {
        try
        {
            var channels = (IChannelAudioVolume)session;
            var source = Guid.Empty;
            channels.GetChannelCount(out var count);
            for (uint i = 0; i < count; i++) channels.SetChannelVolume(i, strength, ref source);
        }
        catch (Exception e) when (e is COMException or InvalidCastException) { }
    }

    public void Dispose()
    {
        _closed = true;
        // The device may already be gone, and then there is nothing left to cancel.
        try { _manager.UnregisterSessionNotification(this); } catch (COMException) { }
        try { _volume.Dispose(); } catch (COMException) { }
        lock (_gate) AudioDevices.Free(_manager);
    }
}
