// The Windows sound system's own interfaces, described so that C# can call them.
// Nothing here makes decisions; AudioDevices.cs uses these definitions.
// The order of methods inside each interface must match Windows exactly, so
// unused methods are kept as placeholders (named "Unused...").

using System.Runtime.InteropServices;

namespace SoundPicker;

// Output = speakers and headphones, Input = microphones.
public enum Flow { Output = 0, Input = 1 }

// Windows keeps a separate default device for each of these purposes.
public enum Role { Console = 0, Multimedia = 1, Communications = 2 }

// Whether Windows can currently use a device. "Unplugged" is also what a paired
// Bluetooth device reports when it is not connected.
[Flags]
public enum DeviceState { Active = 1, Disabled = 2, NotPresent = 4, Unplugged = 8 }

// The address of one property (such as a name) in a device's property list.
[StructLayout(LayoutKind.Sequential)]
public struct PropertyKey(string group, int id)
{
    public Guid Group = new(group);
    public int Id = id;
}

// A value of varying type, as returned by a device's property list.
[StructLayout(LayoutKind.Sequential)]
public struct PropVariant
{
    public const ushort Text = 31; // the type number of a text
    public ushort Type;
    public ushort Reserved1, Reserved2, Reserved3;
    public IntPtr Pointer;
    public IntPtr Extra;
}

// A request addressed directly to a sound driver.
[StructLayout(LayoutKind.Sequential)]
public struct KsProperty
{
    public Guid Set;
    public uint Id;
    public uint Flags;
}

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
public class MMDeviceEnumerator { }

[ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
public class PolicyConfigClient { }

// Finds sound devices.
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IMMDeviceEnumerator
{
    void EnumAudioEndpoints(Flow flow, DeviceState states, out IMMDeviceCollection devices);
    [PreserveSig] int GetDefaultAudioEndpoint(Flow flow, Role role, out IMMDevice? device);
    [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice? device);
    [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
    [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
}

// Windows calls these when something about the sound devices changes.
[ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IMMNotificationClient
{
    void OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, DeviceState state);
    void OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
    void OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
    void OnDefaultDeviceChanged(Flow flow, Role role, [MarshalAs(UnmanagedType.LPWStr)] string? id);
    void OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PropertyKey key);
}

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IMMDeviceCollection
{
    void GetCount(out uint count);
    void Item(uint index, out IMMDevice device);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IMMDevice
{
    [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object? result);
    void OpenPropertyStore(int access, out IPropertyStore store);
    void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    void GetState(out DeviceState state);
}

[ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IPropertyStore
{
    void UnusedGetCount(out uint count);
    void UnusedGetAt(uint index, out PropertyKey key);
    [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
}

// Shows how a sound device is wired to the driver behind it.
[ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IDeviceTopology
{
    void UnusedGetConnectorCount(out uint count);
    void GetConnector(uint index, out IConnector connector);
}

[ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IConnector
{
    void UnusedGetType(out int type);
    void UnusedGetDataFlow(out int flow);
    void UnusedConnectTo(IConnector other);
    void UnusedDisconnect();
    void UnusedIsConnected(out int connected);
    void UnusedGetConnectedTo(out IConnector other);
    void UnusedGetConnectorIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
    void GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
}

// Windows calls this when the volume of a device changes or it is muted.
[ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAudioEndpointVolumeCallback
{
    void OnNotify(IntPtr details);
}

// Reads and changes the volume of one device.
[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAudioEndpointVolume
{
    [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallback client);
    [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback client);
    void Unused3(); void Unused4();
    void SetMasterVolumeLevelScalar(float level, ref Guid source);
    void Unused5();
    void GetMasterVolumeLevelScalar(out float level);
    void Unused6(); void Unused7(); void Unused8(); void Unused9();
    void SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid source);
    void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
}

// Lists the programs that use a device ("sessions"), and reports new ones.
[ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAudioSessionManager2
{
    void Unused1(); void Unused2();
    void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    void RegisterSessionNotification(IAudioSessionNotification client);
    void UnregisterSessionNotification(IAudioSessionNotification client);
}

[ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAudioSessionEnumerator
{
    void GetCount(out int count);
    [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object? session);
}

// Windows calls this when a program starts to use a device.
[ComImport, Guid("641DD20B-4D41-49CC-ABA3-174B9477BB08"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAudioSessionNotification
{
    void OnSessionCreated([MarshalAs(UnmanagedType.IUnknown)] object session);
}

// Changes the strength of the left, right and other channels of one program.
[ComImport, Guid("1C158861-B533-4B30-B1CF-E853E51C59B8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IChannelAudioVolume
{
    void GetChannelCount(out uint count);
    void SetChannelVolume(uint index, float level, ref Guid source);
    void GetChannelVolume(uint index, out float level);
}

// Opens a device to play sound, or to read what plays on it.
[ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAudioClient
{
    void Initialize(int shareMode, int flags, long bufferTime, long period, IntPtr format, ref Guid session);
    void GetBufferSize(out int frames);
    void UnusedGetStreamLatency(out long latency);
    void GetCurrentPadding(out int frames);
    void UnusedIsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
    void GetMixFormat(out IntPtr format);
    void UnusedGetDevicePeriod(out long normal, out long shortest);
    void Start();
    void Stop();
    void Reset();
    void SetEventHandle(IntPtr signal);
    void GetService(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object service);
}

// Takes sound from an opened device. A frame is one sample for each channel (left, right and so on).
[ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAudioCaptureClient
{
    void GetBuffer(out IntPtr data, out int frames, out int flags, out long position, out long time);
    void ReleaseBuffer(int frames);
    void GetNextPacketSize(out int frames);
}

// Hands sound to an opened device.
[ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAudioRenderClient
{
    void GetBuffer(int frames, out IntPtr data);
    void ReleaseBuffer(int frames, int flags);
}

// Makes an opened device play slightly faster or slower.
[ComImport, Guid("F6E4C0A0-46D9-4FB8-BE21-57A3EF2B626C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAudioClockAdjustment
{
    void SetSampleRate(float rate);
}
// Sends requests straight to a sound driver.
[ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IKsControl
{
    [PreserveSig] int KsProperty(ref KsProperty property, uint length, IntPtr data, uint dataLength, out uint returned);
}

// Changes the default sound device. Microsoft doesn't document this interface, but
// Windows offers no official way to do it and sound-switching tools commonly use this.
[ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IPolicyConfig
{
    void Unused1(); void Unused2(); void Unused3(); void Unused4(); void Unused5();
    void Unused6(); void Unused7(); void Unused8();
    [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.Bool)] bool effects, ref PropertyKey key, out PropVariant value);
    [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.Bool)] bool effects, ref PropertyKey key, ref PropVariant value);
    [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, Role role);
}

// How far the glass of a window reaches inwards from each edge; -1 means everywhere.
public struct Margins { public int Left, Right, Top, Bottom; }

// How Windows fills the background of a window: State 4 is glass, 0 is nothing special. The tint holds how strong
// it is, and its blue, green and red.
public struct WindowFill { public int State, Flags; public uint Tint; public int Animation; }

// A change to a window, for the undocumented function below. Setting 19 is the background.
public struct WindowChange { public int Setting; public IntPtr Value; public int Size; }

// Other Windows functions the program uses.
public static class Native
{
    // Tells Windows that any way of running the requested object is fine.
    public const int AnyContext = 23;

    [DllImport("ole32.dll")]
    public static extern int PropVariantClear(ref PropVariant value);

    // Finds a Bluetooth radio that is switched on; fails if there is none.
    [DllImport("bluetoothapis.dll", SetLastError = true)]
    public static extern IntPtr BluetoothFindFirstRadio(ref int parameters, out IntPtr radio);

    [DllImport("bluetoothapis.dll")]
    public static extern bool BluetoothFindRadioClose(IntPtr search);

    [DllImport("kernel32.dll")]
    public static extern bool CloseHandle(IntPtr handle);

    // Lets a thread that handles sound run on time, also when the PC is busy.
    [DllImport("avrt.dll", CharSet = CharSet.Unicode, EntryPoint = "AvSetMmThreadCharacteristicsW")]
    public static extern IntPtr AvSetMmThreadCharacteristics(string task, ref int index);

    [DllImport("avrt.dll")]
    public static extern bool AvRevertMmThreadCharacteristics(IntPtr handle);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    public static extern bool DestroyIcon(IntPtr icon);

    [DllImport("dwmapi.dll")]
    public static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    // Microsoft doesn't document this one. The official glass can't be given a tint of the right strength.
    [DllImport("user32.dll")]
    public static extern bool SetWindowCompositionAttribute(IntPtr window, ref WindowChange change);

    [DllImport("dwmapi.dll")]
    public static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref Margins margins);
}
