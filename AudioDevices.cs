// Lists the sound devices, changes the default one, and asks Bluetooth devices to connect.

using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SoundPicker;

// What a device looks like; decides which tray icon is shown.
public enum DeviceKind { Speaker, Headphones, Screen, Microphone }

// One entry that can be offered in the menu.
//   Key:             stable name used to remember whether the user hid the device
//   Container:       shared by all sound devices that belong to the same physical gadget
//   HiddenByDefault: true for entries most people never want, such as phone-call versions
public record AudioDevice(string Id, string Key, string Name, Flow Flow, DeviceState State,
    bool IsBluetooth, Guid Container, bool HiddenByDefault, DeviceKind Kind)
{
    // What the device is called if the user hasn't renamed it.
    public string OriginalName { get; init; } = Name;

    public bool IsActive => State == DeviceState.Active;

    public string StatusText => (IsBluetooth, IsActive) switch
    {
        (true, true) => "connected",
        (true, false) => "not connected",
        (false, true) => "available",
        _ => "not available"
    };
}

// What happened when a Bluetooth device was asked to connect.
public enum ConnectResult { Asked, BluetoothOff, Refused }

public static class AudioDevices
{
    static readonly PropertyKey FullName = new("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
    static readonly PropertyKey GadgetName = new("b3f8fa53-0004-438e-9003-51a46e139bfc", 6);
    static readonly PropertyKey DriverPath = new("b3f8fa53-0004-438e-9003-51a46e139bfc", 2);
    static readonly PropertyKey FormFactor = new("1da5d803-d492-4edd-8c23-e0c0ffee7f0e", 0);
    static readonly PropertyKey ContainerId = new("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c", 2);

    // Added to the name of the low-quality part of a Bluetooth gadget that is meant for phone calls.
    public const string CallSuffix = " (call quality)";

    // Names the user gave to devices; DeviceNames.cs explains the keys. Other threads read this list,
    // so it is replaced as a whole and never changed.
    public static Dictionary<string, RenamedDevice> CustomNames { get; set; } = [];

    // Gives a Windows object back at once, instead of holding its memory until .NET cleans up.
    internal static void Free(object? windowsObject)
    {
        if (windowsObject != null) Marshal.ReleaseComObject(windowsObject);
    }

    static IMMDeviceEnumerator NewEnumerator() => (IMMDeviceEnumerator)new MMDeviceEnumerator();

    // Asks Windows for one of the controls of a device, such as its volume; returns nothing if there is none.
    internal static T? Activate<T>(string id) where T : class
    {
        var enumerator = NewEnumerator();
        IMMDevice? device = null;
        try
        {
            if (enumerator.GetDevice(id, out device) != 0 || device == null) return null;
            var controlId = typeof(T).GUID;
            return device.Activate(ref controlId, Native.AnyContext, IntPtr.Zero, out var control) == 0 ? (T)control! : null;
        }
        finally { Free(device); Free(enumerator); }
    }

    // Lists all sound devices: wired ones, including those not plugged in now, and paired Bluetooth ones.
    public static List<AudioDevice> List()
    {
        // "FirstName" is the name before the user changed it, so that renaming doesn't affect the comparisons below.
        var found = new List<(AudioDevice Device, string Path, string FirstName)>();
        var enumerator = NewEnumerator();
        foreach (var flow in new[] { Flow.Output, Flow.Input })
        {
            // Asks Windows for the devices, including unplugged and absent ones.
            enumerator.EnumAudioEndpoints(flow, DeviceState.Active | DeviceState.Unplugged | DeviceState.NotPresent, out var devices);
            devices.GetCount(out var count);
            for (uint i = 0; i < count; i++)
            {
                // A device can vanish while it is being read; skip it and carry on.
                IMMDevice? device = null;
                try
                {
                    devices.Item(i, out device);
                    found.Add(Read(device, flow));
                }
                catch (COMException) { }
                finally { Free(device); }
            }
            Free(devices);
        }
        Free(enumerator);

        // Windows keeps records of Bluetooth devices that were removed long ago.
        // Only gadgets that are still paired should be offered while disconnected.
        var paired = found.Where(f => IsPaired(f.Path)).Select(f => f.Device.Container).ToHashSet();

        // Gadgets that offer full-quality music sound, so their phone-call version can be hidden.
        var stereo = found.Where(f => f.Device is { IsBluetooth: true, Flow: Flow.Output } && !IsCallAudio(f.Path))
            .Select(f => f.Device.Container).ToHashSet();

        // Windows also keeps old records of wired devices, often several with the same name.
        var usableNames = found.Where(f => f.Device.IsActive).Select(f => (f.Device.Flow, f.FirstName)).ToHashSet();

        return found
            .Where(f => f.Device.IsActive || (f.Device.IsBluetooth
                ? paired.Contains(f.Device.Container)
                : !usableNames.Contains((f.Device.Flow, f.FirstName))))
            // Old records can repeat a device; keep the most usable one.
            .GroupBy(f => f.Device.IsBluetooth || f.Device.IsActive ? f.Device.Key : $"{f.Device.Flow}|{f.FirstName}")
            .Select(g => g.OrderBy(f => f.Device.State switch
            {
                DeviceState.Active => 0,
                DeviceState.Unplugged => 1,
                _ => 2
            }).First())
            .Select(f => f.Device with
            {
                HiddenByDefault = f.Device.HiddenByDefault ||
                    (f.Device.Flow == Flow.Output && IsCallAudio(f.Path) && stereo.Contains(f.Device.Container))
            })
            .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    // Reads one device's details, together with the path of its driver and its name before the user changed it.
    static (AudioDevice, string, string) Read(IMMDevice device, Flow flow)
    {
        device.GetId(out var id);
        device.GetState(out var state);
        device.OpenPropertyStore(0, out var store);
        try { return Read(store, id, state, flow); }
        finally { Free(store); }
    }

    static (AudioDevice, string, string) Read(IPropertyStore store, string id, DeviceState state, Flow flow)
    {
        var path = ReadText(store, DriverPath) ?? "";
        var bluetooth = path.Contains("BTHENUM", StringComparison.OrdinalIgnoreCase)
            || path.Contains("BTHHFENUM", StringComparison.OrdinalIgnoreCase)
            || path.Contains("BTHLE", StringComparison.OrdinalIgnoreCase);

        var name = ReadText(store, FullName) ?? ReadText(store, GadgetName) ?? "Unnamed device";
        var container = ReadGuid(store, ContainerId);
        var key = id;
        var renamed = CustomNames.GetValueOrDefault(DeviceNames.KeyOf(bluetooth, container, id));
        // Windows shows a renamed device as "New name (Model)"; this puts the old name back in front.
        if (renamed != null && renamed.Before.TryGetValue(id, out var before) && name.StartsWith(renamed.Name + " ("))
            name = before + name[renamed.Name.Length..];
        // Unplugged wired devices and the "Internal AUX Jack" entries that some drivers add appear only if the user ticks them.
        var hidden = !bluetooth && (state != DeviceState.Active || name.StartsWith("Internal AUX Jack"));
        if (bluetooth)
        {
            // "HF Audio" and "A2DP SNK" mean the gadget is a phone that plays through this PC,
            // not a speaker or headset, so it's rarely wanted in the list.
            var raw = ReadText(store, GadgetName) ?? name;
            hidden = raw.EndsWith("HF Audio") || raw.EndsWith("A2DP SNK");
            name = Regex.Replace(raw, @"( Hands-Free( HF Audio)?| A2DP SNK)$", "");

            if (container != Guid.Empty) key = $"{container}|{flow}|{(IsCallAudio(path) ? "call" : "music")}";
        }
        // The type comes from the original name, because the model can tell it.
        var kind = KindOf(store, name, flow);
        var shown = renamed?.Name ?? name;
        if (bluetooth && IsCallAudio(path) && flow == Flow.Output) shown += CallSuffix;
        return (new AudioDevice(id, key, shown, flow, state, bluetooth, container, hidden, kind) { OriginalName = name }, path, name);
    }

    // Works out what a device looks like from the type Windows reports for it.
    static DeviceKind KindOf(IPropertyStore store, string name, Flow flow)
    {
        if (flow == Flow.Input) return DeviceKind.Microphone;
        // Sony's SRS models are speakers, but some introduce themselves as headphones.
        if (name.StartsWith("SRS-", StringComparison.OrdinalIgnoreCase)) return DeviceKind.Speaker;
        return ReadNumber(store, FormFactor) switch
        {
            3 or 5 => DeviceKind.Headphones, // headphones, headset
            9 => DeviceKind.Screen,          // TV, monitor or projector
            _ => DeviceKind.Speaker
        };
    }

    // Bluetooth gadgets have a separate low-quality sound device for phone calls.
    static bool IsCallAudio(string path) => path.Contains("BTHHFENUM", StringComparison.OrdinalIgnoreCase);

    // Checks Windows' list of paired devices, using the 12-character Bluetooth address
    // found in the driver path.
    static bool IsPaired(string path)
    {
        var match = Regex.Match(path, @"&([0-9A-F]{12})_C[0-9A-F]+$", RegexOptions.IgnoreCase);
        if (!match.Success) return false;
        using var key = Registry.LocalMachine.OpenSubKey(
            @"SYSTEM\CurrentControlSet\Services\BTHPORT\Parameters\Devices\" + match.Groups[1].Value);
        return key != null;
    }

    // Returns the current state of one device; "not present" if Windows no longer knows it.
    public static DeviceState GetState(string id)
    {
        var enumerator = NewEnumerator();
        IMMDevice? device = null;
        try
        {
            if (enumerator.GetDevice(id, out device) != 0 || device == null) return DeviceState.NotPresent;
            device.GetState(out var state);
            return state;
        }
        finally { Free(device); Free(enumerator); }
    }

    // Returns the ID of the default device, or nothing if there is none.
    public static string? GetDefault(Flow flow, Role role = Role.Console)
    {
        var enumerator = NewEnumerator();
        IMMDevice? device = null;
        try
        {
            if (enumerator.GetDefaultAudioEndpoint(flow, role, out device) != 0 || device == null) return null;
            device.GetId(out var id);
            return id;
        }
        finally { Free(device); Free(enumerator); }
    }

    // Makes a device the default for the given purpose. Returns whether Windows accepted it.
    public static bool SetDefault(string id, Role role) =>
        ((IPolicyConfig)new PolicyConfigClient()).SetDefaultEndpoint(id, role) >= 0;

    // Makes a device the default for everything: general sound, music and calls.
    public static bool SetDefault(string id)
    {
        var ok = true;
        foreach (var role in Enum.GetValues<Role>()) ok &= SetDefault(id, role);
        return ok;
    }

    // Asks Windows to connect all sound parts of a Bluetooth gadget. This only starts the
    // attempt: the device becomes active some seconds later if it is on and in range.
    public static ConnectResult Connect(AudioDevice target)
    {
        if (!IsBluetoothOn()) return ConnectResult.BluetoothOff;
        // The chosen part goes first, because that is the one the user is waiting for.
        var accepted = Ask(target);
        foreach (var part in List().Where(d => d.IsBluetooth && !d.IsActive && d.Id != target.Id
                     && d.Container != Guid.Empty && d.Container == target.Container))
            accepted |= Ask(part);
        return accepted ? ConnectResult.Asked : ConnectResult.Refused;
    }

    // Asks one part of a gadget to connect. Returns whether Windows accepted the request.
    static bool Ask(AudioDevice part)
    {
        try
        {
            var code = RequestReconnect(part.Id);
            Log.Write($"Asked '{part.Name}' ({part.Flow}) to connect, Windows answered 0x{code:X8}");
            return code >= 0;
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            Log.Write($"Could not ask '{part.Name}' ({part.Flow}) to connect: {e.Message}");
            return false;
        }
    }

    // Finds the Bluetooth driver behind a sound device and sends it the "reconnect" request.
    static int RequestReconnect(string id)
    {
        var enumerator = NewEnumerator();
        Marshal.ThrowExceptionForHR(enumerator.GetDevice(id, out var endpoint));

        // The device's wiring diagram tells which driver it is attached to.
        var topologyId = typeof(IDeviceTopology).GUID;
        Marshal.ThrowExceptionForHR(endpoint!.Activate(ref topologyId, Native.AnyContext, IntPtr.Zero, out var topology));
        ((IDeviceTopology)topology!).GetConnector(0, out var connector);
        connector.GetDeviceIdConnectedTo(out var driverId);
        Marshal.ThrowExceptionForHR(enumerator.GetDevice(driverId, out var driver));

        var controlId = typeof(IKsControl).GUID;
        Marshal.ThrowExceptionForHR(driver!.Activate(ref controlId, Native.AnyContext, IntPtr.Zero, out var control));

        // Request 0 of the Bluetooth audio group is "connect now"; flag 1 means "get",
        // which is how Microsoft documents that it must be sent.
        var request = new KsProperty { Set = new("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D"), Id = 0, Flags = 1 };
        return ((IKsControl)control!).KsProperty(ref request, (uint)Marshal.SizeOf<KsProperty>(), IntPtr.Zero, 0, out _);
    }

    // Tells whether this PC has a Bluetooth radio that is switched on.
    static bool IsBluetoothOn()
    {
        var size = 4;
        var search = Native.BluetoothFindFirstRadio(ref size, out var radio);
        if (search == IntPtr.Zero) return false;
        Native.CloseHandle(radio);
        Native.BluetoothFindRadioClose(search);
        return true;
    }

    static string? ReadText(IPropertyStore store, PropertyKey key)
    {
        if (store.GetValue(ref key, out var value) != 0) return null;
        try { return value.Type == PropVariant.Text ? Marshal.PtrToStringUni(value.Pointer) : null; }
        finally { Native.PropVariantClear(ref value); }
    }

    static int ReadNumber(IPropertyStore store, PropertyKey key)
    {
        if (store.GetValue(ref key, out var value) != 0) return -1;
        try { return value.Type == 19 ? (int)value.Pointer : -1; } // 19 = whole number
        finally { Native.PropVariantClear(ref value); }
    }

    static Guid ReadGuid(IPropertyStore store, PropertyKey key)
    {
        if (store.GetValue(ref key, out var value) != 0) return Guid.Empty;
        try { return value.Type == 72 ? Marshal.PtrToStructure<Guid>(value.Pointer) : Guid.Empty; } // 72 = unique ID
        finally { Native.PropVariantClear(ref value); }
    }
}
