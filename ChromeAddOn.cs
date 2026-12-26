// The connection to ChromeSoundPicker, the optional extension for Chrome in the folder of the same name.
// When its list is opened, Chrome starts a second copy of this program, which tells it the devices to show and ends.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace SoundPicker;

static class ChromeAddOn
{
    // The name the extension asks for, and the address of the extension. Both are repeated in its own files.
    const string Name = "chromesoundpicker.helper";
    const string Extension = "chrome-extension://bgmialkpdchfjiofknfckaeiaabebjno/";
    const string Entry = @"Software\Google\Chrome\NativeMessagingHosts\" + Name;

    // Tells Chrome where this program is.
    static readonly string Description = Path.Combine(Path.GetDirectoryName(Log.FilePath)!, Name + ".json");

    // Chrome passes the address of the extension that asks.
    public static bool IsAsking(string[] arguments) => arguments.FirstOrDefault()?.StartsWith("chrome-extension://") == true;

    // Sends the devices that are connected and ticked in the settings, with the name and type shown here and the
    // name Chrome uses. It only reads.
    public static int Answer()
    {
        object reply;
        try
        {
            var settings = Settings.Load();
            AudioDevices.CustomNames = settings.Renamed;
            reply = new
            {
                devices = AudioDevices.List()
                    .Where(d => d.Flow == Flow.Output && d.IsActive && settings.IsShown(d))
                    .Select(d => new { name = d.Name, label = WindowsName(d.Id) ?? d.Name, kind = settings.KindOf(d).ToString() }).ToList()
            };
        }
        catch (Exception e)
        {
            Log.Write($"Could not list the devices for Chrome: {e}");
            reply = new { error = e.Message };
        }
        // Chrome's message form: the length in 4 bytes, then the text.
        var text = JsonSerializer.SerializeToUtf8Bytes(reply);
        var length = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, text.Length);
        using var output = Console.OpenStandardOutput();
        output.Write(length);
        output.Write(text);
        return 0;
    }

    // Asks Windows for the full name of a device, such as "Speakers (Realtek(R) Audio)". Chrome shows the same name to pages.
    static string? WindowsName(string id)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        if (enumerator.GetDevice(id, out var device) != 0 || device == null) return null;
        device.OpenPropertyStore(0, out var store);
        var fullName = new PropertyKey("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
        if (store.GetValue(ref fullName, out var value) != 0) return null;
        try { return value.Type == PropVariant.Text ? Marshal.PtrToStringUni(value.Pointer) : null; }
        finally { Native.PropVariantClear(ref value); }
    }

    // Done at every start, so that the connection still works after the program was moved.
    // WARNING: writes to the registry, so that Chrome can find this program. It only touches its own entry, for the current
    // user, and only this one extension may use it. If the folder of the extension was deleted, the entry is removed again.
    public static void Connect()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(Entry);
            var connected = key?.GetValue("") as string == Description;
            if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "ChromeSoundPicker", "manifest.json")))
            {
                if (!connected) return;
                Registry.CurrentUser.DeleteSubKey(Entry, false);
                File.Delete(Description);
                return;
            }
            var text = JsonSerializer.Serialize(new
            {
                name = Name, description = "Lists the devices shown in Sound Picker", path = Environment.ProcessPath, type = "stdio",
                allowed_origins = new[] { Extension }
            });
            if (connected && File.Exists(Description) && File.ReadAllText(Description) == text) return;
            Directory.CreateDirectory(Path.GetDirectoryName(Description)!);
            File.WriteAllText(Description, text);
            using var entry = Registry.CurrentUser.CreateSubKey(Entry);
            entry.SetValue("", Description);
        }
        // Without the connection, the extension still works, but lists all devices.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Write($"Could not connect to the add-on for Chrome: {e.Message}");
        }
    }
}
