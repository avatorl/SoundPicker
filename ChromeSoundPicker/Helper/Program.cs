// Tells the ChromeSoundPicker extension which output devices SoundPicker shows. It only reads.
// Started by Chrome: answers one question and ends. Started by the user: registers itself with Chrome.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using SoundPicker;

const string Name = "chromesoundpicker.helper";
const string Extension = "chrome-extension://bgmialkpdchfjiofknfckaeiaabebjno/";

// Chrome passes the address of the extension that asks.
if (args.Length > 0 && args[0].StartsWith("chrome-extension://")) return Answer();
return Register(quiet: args.Contains("--quiet"));

// Sends the devices that are connected and ticked in SoundPicker, with the name and type shown there and the
// name Chrome uses.
static int Answer()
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

// WARNING: writes to the registry, so that Chrome can find this program. It only adds its own entry for the current user,
// and only this one extension may use it. Without it, the extension still works, but lists all devices.
static int Register(bool quiet)
{
    try
    {
        var file = Path.Combine(AppContext.BaseDirectory, Name + ".json");
        File.WriteAllText(file, JsonSerializer.Serialize(new
        {
            name = Name, description = "Lists the devices shown in SoundPicker", path = Environment.ProcessPath, type = "stdio",
            allowed_origins = new[] { Extension }
        }));
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Google\Chrome\NativeMessagingHosts\" + Name);
        key.SetValue("", file);
        if (!quiet) MessageBox.Show("Done. ChromeSoundPicker now shows the devices you ticked in SoundPicker.", "ChromeSoundPicker");
        return 0;
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
        if (!quiet) MessageBox.Show("ChromeSoundPicker could not be set up, so it will list all devices. Check that this folder isn't write-protected, then try again.\n\nDetails: " + e.Message, "ChromeSoundPicker");
        return 1;
    }
}

namespace SoundPicker
{
    // SoundPicker's settings file also holds its colours. This program doesn't need them, only a place to read them into.
    public enum Look { }
}
