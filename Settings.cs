// Remembers the user's choices, writes the troubleshooting log, and controls starting with Windows.

using System.Text.Json;
using Microsoft.Win32;

namespace SoundPicker;

// The user's choices: devices to show, corrected device types, start volumes, shortcuts and volume keys.
public class Settings
{
    static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SoundPicker", "settings.json");

    // Device key -> show it or not. Devices the user never touched are absent.
    public Dictionary<string, bool> Shown { get; set; } = [];

    // Device key -> the type the user picked, for devices that Windows describes wrongly.
    public Dictionary<string, DeviceKind> Kinds { get; set; } = [];

    // Devices that the user renamed; DeviceNames.cs explains the keys.
    public Dictionary<string, RenamedDevice> Renamed { get; set; } = [];

    // Keys of Bluetooth devices that ignore the volume, so that the PC lowers their sound itself.
    // The second list has devices for which that was switched off again; PcVolume.cs explains why.
    // Other threads read these lists, so they are replaced as a whole and never changed.
    public List<string> PcVolume { get; set; } = [];
    public List<string> PcVolumeEnded { get; set; } = [];

    // Whether Alt+1 to Alt+9 (switch devices) and Alt+~ (mute) work in every program.
    public bool UseHotKeys { get; set; } = true;

    // Whether the volume keys and headphone buttons move in larger steps (0, 10, 20 ... 100%) and show the volume bar.
    // Off until the user asks for it, because people don't expect this program to change those keys.
    public bool UseVolumeSteps { get; set; }

    // Whether an icon on the screen tells that the microphone was turned off or on, instead of the popup
    // of Lenovo laptops. Nothing until the user chooses; it is then on only where that popup exists.
    // Popups of other brands can't be hidden, so there the user could see two at once.
    public bool? ShowMicrophoneIcon { get; set; }

    // Whether the PC stays silent when a Bluetooth device in use disconnects by itself. Off until the user asks for it.
    public bool StaySilent { get; set; }

    // Whether what is behind the menu and the settings window shines through, blurred. Otherwise they are solid grey.
    public bool SeeThroughMenu { get; set; }

    // IDs of devices that are muted for that reason right now.
    public List<string> Silenced { get; set; } = [];

    // The volume, in percent, that a device gets when it is chosen. Values outside 1 to 100,
    // for example from a hand-edited file, are brought back into that range.
    int _headphonesVolume = 75, _speakersVolume = 25;
    public int HeadphonesVolume { get => _headphonesVolume; set => _headphonesVolume = Math.Clamp(value, 1, 100); }
    public int SpeakersVolume { get => _speakersVolume; set => _speakersVolume = Math.Clamp(value, 1, 100); }

    // Everything that isn't headphones, such as a TV, counts as speakers.
    public int StartVolumeOf(AudioDevice device) =>
        KindOf(device) == DeviceKind.Headphones ? HeadphonesVolume : SpeakersVolume;

    public DeviceKind KindOf(AudioDevice device) => Kinds.TryGetValue(device.Key, out var kind) ? kind : device.Kind;

    // The user's own choice counts. Until there is one, the menu leaves out screens and other devices
    // that are rarely wanted.
    public bool IsShown(AudioDevice device) => Shown.TryGetValue(device.Key, out var shown) ? shown
        : !device.HiddenByDefault && KindOf(device) != DeviceKind.Screen;

    // Reads the saved choices; a missing or damaged file simply means "no choices yet".
    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Write($"Could not read settings, using defaults: {e.Message}");
        }
        return new();
    }

    // WARNING: replaces the settings file. The new version is written beside it first, so an
    // interrupted save can't leave a half-written file.
    public bool Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath + ".new", JsonSerializer.Serialize(this));
            File.Move(FilePath + ".new", FilePath, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"Could not save settings: {e.Message}");
            return false;
        }
    }
}

// Controls whether the program starts when the user signs in to Windows.
public static class Autostart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName = "SoundPicker";

    public static bool IsOn
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string;
        }
    }

    // WARNING: changes the registry list of programs that start with Windows. It only touches
    // this program's own entry, for the current user, so other programs are unaffected.
    public static void Set(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) key.SetValue(ValueName, $"\"{Environment.ProcessPath}\"");
        else key.DeleteValue(ValueName, false);
    }
}

// Writes technical details to a file, so that messages on screen can stay simple.
public static class Log
{
    public static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SoundPicker", "log.txt");
    static readonly Lock Gate = new();

    public static void Write(string text)
    {
        lock (Gate)
        {
            // Logging must never disturb the program, so failures are ignored.
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                // WARNING: deletes this program's own log once it passes about 500 KB,
                // so it can't grow forever.
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 500_000) File.Delete(FilePath);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
