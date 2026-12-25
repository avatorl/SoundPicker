// Gives devices a name chosen by the user, in Sound Picker and in Windows.

using System.Runtime.InteropServices;

namespace SoundPicker;

// The chosen name of one device, and what Windows called each of its parts before (by device ID).
public record RenamedDevice(string Name, Dictionary<string, string> Before);

public static class DeviceNames
{
    // Windows shows a device as "Headphones (Model)". This is the part before the brackets, which is
    // also what "Rename" in the Windows sound settings changes.
    static readonly PropertyKey FirstPart = new("a45c254e-df1c-4efd-8020-67d146a850e0", 2);

    // The key under which a name is kept. All parts of a Bluetooth gadget share one name. Wired devices are
    // named one by one, because everything built into a laptop counts as the same gadget.
    public static string KeyOf(bool bluetooth, Guid container, string id) =>
        bluetooth && container != Guid.Empty ? container.ToString() : id;
    public static string KeyOf(AudioDevice device) => KeyOf(device.IsBluetooth, device.Container, device.Id);

    // Makes the device list show the names from the settings.
    public static void Use(Settings settings) => AudioDevices.CustomNames = new(settings.Renamed);

    // The part of a device's name that the user can change, to start typing with.
    public static string Changeable(Settings settings, AudioDevice device) =>
        settings.Renamed.TryGetValue(KeyOf(device), out var renamed) ? renamed.Name
        : device.IsBluetooth ? device.Name.Replace(AudioDevices.CallSuffix, "")
        : Read(device.Id) ?? device.Name;

    // Renames a device, for Bluetooth with all its parts (music, calls and microphone), or gives it its old name
    // back if "name" is null. The caller saves the settings. Returns whether Windows accepted every change;
    // Sound Picker itself uses the new name in any case.
    public static bool Rename(Settings settings, AudioDevice device, string? name)
    {
        var key = KeyOf(device);
        var earlier = settings.Renamed.GetValueOrDefault(key);
        var ok = true;
        settings.Renamed.Remove(key);
        // WARNING: changes device names in Windows, for all programs. The old names are kept in the settings,
        // so that they can be put back.
        if (name != null)
        {
            var before = new Dictionary<string, string>(earlier?.Before ?? []);
            foreach (var part in AudioDevices.List().Where(d => KeyOf(d) == key))
            {
                if (!before.ContainsKey(part.Id) && Read(part.Id) is { } old) before[part.Id] = old;
                ok &= Write(part.Id, name);
            }
            settings.Renamed[key] = new(name, before);
        }
        else if (earlier != null)
        {
            // A part that Windows has removed since, for example after pairing again, has no name to put back.
            foreach (var (id, old) in earlier.Before)
                if (Read(id) != null) ok &= Write(id, old);
        }
        Use(settings);
        return ok;
    }

    // Asks Windows for the first part of a device's name; returns nothing if the device is gone.
    static string? Read(string id)
    {
        var policy = (IPolicyConfig)new PolicyConfigClient();
        var key = FirstPart;
        if (policy.GetPropertyValue(id, false, ref key, out var value) < 0) return null;
        try { return value.Type == PropVariant.Text ? Marshal.PtrToStringUni(value.Pointer) : null; }
        finally { Native.PropVariantClear(ref value); }
    }

    // Asks Windows to change that part. Returns whether it was accepted.
    static bool Write(string id, string name)
    {
        var policy = (IPolicyConfig)new PolicyConfigClient();
        var key = FirstPart;
        var value = new PropVariant { Type = PropVariant.Text, Pointer = Marshal.StringToCoTaskMemUni(name) };
        try
        {
            var code = policy.SetPropertyValue(id, false, ref key, ref value);
            if (code < 0) Log.Write($"Windows did not accept the name '{name}', answer 0x{code:X8}");
            return code >= 0;
        }
        finally { Native.PropVariantClear(ref value); } // also frees the text
    }
}
