// The amplifier and the equalizer. Windows can't make sound louder than 100% or change its tone, so an engine
// does that work: the one of the free program Equalizer APO. AmplifierSetup.cs installs it. This file only writes
// its settings: one file of our own in its settings folder, and a line in its main file that includes ours. The
// engine notices a change by itself and applies it at once, also while Sound Picker isn't running.

using System.Text;
using Microsoft.Win32;

namespace SoundPicker;

// What is done to the sound of one device: how much louder it is made, and the change for each band of the
// equalizer. All numbers are in decibels (dB); 0 is no change.
public class Tuning
{
    public int Gain { get; set; }
    public int[] Bands { get; } = new int[EqualizerApo.Bands.Length];
    public bool IsFlat => Bands.All(b => b == 0);
}

public static class EqualizerApo
{
    const string OurFile = "SoundPicker.txt", MainFile = "config.txt";

    // The middle of each band in hertz, from low tones to high ones, and the largest change in either direction.
    public static readonly int[] Bands = [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];
    public const int MostChange = 12;

    // The choices for the amplifier. More than this mostly gives distortion.
    public static readonly int[] Gains = [0, 3, 6, 10];

    // The two parts of the engine that Windows loads for a device it was switched on for.
    internal static readonly string[] Parts = ["{EACD2258-FCAC-4FF4-B36D-419E924A6D79}", "{EC1CC9CE-FAED-4822-828A-82A81A6F018F}"];

    // The settings folder of the engine, or nothing if it isn't installed.
    static string? Folder
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\EqualizerAPO");
            return key?.GetValue("ConfigPath") is string folder && Directory.Exists(folder) ? folder : null;
        }
    }

    // The last part of a device ID, by which the engine knows the device too.
    internal static string ShortId(string id) => id[(id.LastIndexOf('.') + 1)..];

    // Whether the engine was switched on for this device, so that the amplifier and equalizer work.
    public static bool Handles(string id) => Folder != null && IsAttached(ShortId(id));

    // Whether Windows uses the engine for a device, given by its short ID.
    internal static bool IsAttached(string device)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\{device}\FxProperties");
        return key != null && key.GetValueNames().Select(name => key.GetValue(name)).Any(value =>
            (value as string[] ?? [value as string ?? ""]).Any(v => Parts.Contains(v, StringComparer.OrdinalIgnoreCase)));
    }

    // What is done to the sound of a device now.
    public static Tuning Read(string id) => Folder is { } folder && ReadAll(folder).TryGetValue(ShortId(id), out var tuning) ? tuning : new();

    // Changes what is done to the sound of a device. The settings of other devices are kept.
    public static void Save(string id, Tuning tuning)
    {
        var folder = Folder ?? throw new IOException("The engine is not installed.");
        var all = ReadAll(folder);
        all[ShortId(id)] = tuning;

        List<string> lines =
        [
            "# Written by Sound Picker, which replaces this file at every change. Put your own settings in another file.",
            "Channel: all"
        ];
        foreach (var (device, t) in all.Where(p => p.Value.Gain != 0 || !p.Value.IsFlat))
        {
            lines.Add($"Device: {device}");
            if (t.Gain != 0) lines.Add($"Preamp: {t.Gain} dB");
            if (!t.IsFlat) lines.Add("GraphicEQ: " + string.Join("; ", Bands.Zip(t.Bands, (band, change) => $"{band} {change}")));
        }
        lines.Add("Device: all"); // so that anything the user adds after our line isn't limited to one device

        // WARNING: replaces the content of our own file in the folder of the engine; no other file is replaced.
        Write(Path.Combine(folder, OurFile), string.Join("\r\n", lines) + "\r\n", false);

        // WARNING: changes the main settings file of the engine, once. It only adds lines at the end, so
        // the user's own settings stay as they are. The first two lines undo a choice of one device or channel
        // that the user's settings may end with; otherwise ours could be skipped.
        if (!IsIncluded(folder)) Write(Path.Combine(folder, MainFile), $"\r\nDevice: all\r\nChannel: all\r\nInclude: {OurFile}\r\n", true);
    }

    // Writes a file while nobody else can open it. The engine waits until that is over, so it never reads half a
    // file. The other way round, it may be reading at this moment, which takes a few milliseconds; then it is tried
    // again. A second file that takes the place of the first can't be used here: the engine starts to read as soon as
    // it notices the second one, and that blocks the exchange.
    static void Write(string file, string text, bool add)
    {
        var content = Encoding.UTF8.GetBytes(text);
        for (var attempt = 1; ; attempt++)
            try
            {
                using var stream = new FileStream(file, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
                if (add) stream.Seek(0, SeekOrigin.End);
                else stream.SetLength(0);
                stream.Write(content);
                return;
            }
            catch (IOException) when (attempt < 100) { Thread.Sleep(10); } // at most about a second in total
    }

    // Whether the main settings file uses ours. The user can remove that line; then nothing of ours is in effect.
    static bool IsIncluded(string folder)
    {
        var main = Path.Combine(folder, MainFile);
        return File.Exists(main) && File.ReadLines(main).Any(l => Split(l) is ("Include", var name) && name.Equals(OurFile, StringComparison.OrdinalIgnoreCase));
    }

    // Reads our file: the short ID of each device with its tuning. Lines that make no sense, for example after
    // a change by hand, are skipped.
    static Dictionary<string, Tuning> ReadAll(string folder)
    {
        var all = new Dictionary<string, Tuning>(StringComparer.OrdinalIgnoreCase);
        var file = Path.Combine(folder, OurFile);
        if (!File.Exists(file) || !IsIncluded(folder)) return all;
        Tuning? tuning = null;
        foreach (var line in File.ReadAllLines(file))
            switch (Split(line))
            {
                case ("Device", var device):
                    tuning = device == "all" ? null : all[device] = new();
                    break;
                case ("Preamp", var gain) when tuning != null && int.TryParse(gain.Split(' ')[0], out var number):
                    tuning.Gain = Math.Clamp(number, 0, Gains[^1]);
                    break;
                case ("GraphicEQ", var bands) when tuning != null:
                    foreach (var band in bands.Split(';'))
                        if (band.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var hertz, var change] && int.TryParse(hertz, out var h)
                            && int.TryParse(change, out var c) && Array.IndexOf(Bands, h) is >= 0 and var place)
                            tuning.Bands[place] = Math.Clamp(c, -MostChange, MostChange);
                    break;
            }
        return all;
    }

    // Splits a line such as "Preamp: 6 dB" into its command and the rest.
    static (string Command, string Value) Split(string line) =>
        line.IndexOf(':') is > 0 and var colon ? (line[..colon].Trim(), line[(colon + 1)..].Trim()) : ("", "");
}
