// Lets Windows report changes to sound devices, so the program doesn't have to keep checking.

using System.Runtime.InteropServices;

namespace SoundPicker;

// Calls "changed" when a device is connected, disconnected, added or removed, or when the
// default changes. It is called on one of Windows' own threads and must return at once.
public class DeviceWatcher : IMMNotificationClient, IDisposable
{
    readonly Action _changed;
    // Kept for as long as the reports are wanted; without it Windows stops sending them.
    readonly IMMDeviceEnumerator _enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();

    public DeviceWatcher(Action changed)
    {
        _changed = changed;
        Marshal.ThrowExceptionForHR(_enumerator.RegisterEndpointNotificationCallback(this));
    }

    void IMMNotificationClient.OnDeviceStateChanged(string id, DeviceState state) => _changed();
    void IMMNotificationClient.OnDeviceAdded(string id) => _changed();
    void IMMNotificationClient.OnDeviceRemoved(string id) => _changed();
    void IMMNotificationClient.OnDefaultDeviceChanged(Flow flow, Role role, string? id) => _changed();
    void IMMNotificationClient.OnPropertyValueChanged(string id, PropertyKey key) { } // happens often and is of no interest

    public void Dispose() => _enumerator.UnregisterEndpointNotificationCallback(this);
}
