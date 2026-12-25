// Switches the amplifier and equalizer on or off for a device, when the user ticks it in the settings window.
// The work on the sound itself is done by an engine that runs inside the sound service of Windows: the engine of
// Equalizer APO, which comes along in the folder "engine". This file installs it when the first device is ticked,
// and removes it again when the last one is unticked.
// All of this needs administrator rights, so Sound Picker starts a second copy of itself with those rights, which
// does only this and then quits.

using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace SoundPicker;

// How switching ended. Unsupported: Windows doesn't use the engine for this device, so everything was undone.
public enum SetupResult { Done, Failed, Unsupported, Cancelled }

public static class AmplifierSetup
{
    public const string Command = "--amplifier"; // tells the second copy what it is for

    const string EngineKey = @"SOFTWARE\EqualizerAPO", DevicesKey = EngineKey + @"\Child APOs";
    const string OutputsKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render";
    const string SoundKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Audio", ProtectionValue = "DisableProtectedAudioDG";
    const string EngineFile = "EqualizerAPO.dll";

    static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "SoundPicker Engine");
    static readonly string Supplied = Path.Combine(AppContext.BaseDirectory, "engine");

    // The files of the engine with their fingerprints (SHA-256). Only exactly these files are installed, because
    // they will run with the rights of Windows' sound service.
    static readonly Dictionary<string, string> Files = new()
    {
        [EngineFile] = "fb73fc8b94f271464ae4f83918bb3cb3243c4f50a8035c07fa538ad16ad66aa4",
        ["fftw3f.dll"] = "6c5df497751d694e9c617f4c931a7f870b64784cb1a0ef09fccc155bc86d1232",
        ["sndfile.dll"] = "4e3bd2de8e1485110eaebef8e1239471f73d608773831c323bf528e05645655e",
        ["msvcp140.dll"] = "a4c2229bdc2a2a630acdc095b4d86008e5c3e3bc7773174354f3da4f5beb9cde",
        ["vcruntime140.dll"] = "02c6aa0e6e624411a9f19b0360a7865ab15908e26024510e5c38a9c08362c35a",
        ["vcruntime140_1.dll"] = "7dd9aa02e271c68ca6d5f18d651d23a15d7259715af43326578f7dde27f37637"
    };

    // Windows keeps a list of sound effects for each device. These are the names of the places in it: 1 and 2 are
    // for older drivers, 5 to 7 for newer ones, and 13 to 15 for drivers with several effects at once.
    static string Place(int number) => $"{{d04e05a6-594b-4fb6-a80d-01af5eed7d1d}},{number}";
    static readonly int[] Places = [1, 2, 5, 6, 7];
    // The kinds of sound (music, calls and so on) an effect in place 5, 6 or 7 is for, and the one for all of them.
    static string Kinds(int place) => $"{{d3993a3f-99c2-4402-b5ec-a92a0367664b}},{place}";
    const string AllKinds = "{C18E2F7E-933D-4965-B7D1-1EEF228D2AF3}";
    const string EffectsOff = "{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5"; // set if the user switched off all effects
    const string Combined = "{b3f8fa53-0004-438e-9003-51a46e139bfc},41"; // set for Bluetooth devices that Windows 11 combines
    const string Nothing = "!VALUE"; // how the engine notes that a place was empty before
    const string Added = "SoundPickerAdded", WereOff = "SoundPickerEffectsWereOff", ProtectionChanged = "SoundPickerChangedProtection";

    // The pairs of places that the two parts of the engine can take. Which pair works depends on the driver.
    static readonly (int First, int Second) Old = (1, 2), Usual = (5, 7), ForCombined = (5, 6);

    // ---- In Sound Picker itself ----

    // Whether the engine can be added to a device. Windows lets nobody but itself create a list of effects, so
    // a device without one is left alone.
    public static bool IsPossible(string id)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"{OutputsKey}\{EqualizerApo.ShortId(id)}\FxProperties");
        return key != null;
    }

    // Whether the engine is there: installed already, or in the folder next to the program.
    public static bool EngineIsAvailable => EngineInUse() != null || Files.Keys.All(f => File.Exists(Path.Combine(Supplied, f)));

    // Starts the copy with administrator rights and waits for it. Windows asks the user for permission first.
    public static async Task<SetupResult> Switch(string id, bool on)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!, $"{Command} {(on ? "on" : "off")} {EqualizerApo.ShortId(id)}")
            { UseShellExecute = true, Verb = "runas" };
        try
        {
            using var copy = Process.Start(start);
            if (copy == null) return SetupResult.Failed;
            await copy.WaitForExitAsync();
            return Enum.IsDefined((SetupResult)copy.ExitCode) ? (SetupResult)copy.ExitCode : SetupResult.Failed;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return SetupResult.Cancelled; } // the user answered No
    }

    // ---- In the copy with administrator rights ----

    // Does what the command line asks for. The answer goes back as the exit code of the program.
    public static SetupResult Run(string[] arguments)
    {
        // Only a real device ID is accepted, because it becomes part of the names of settings.
        if (arguments is not [_, "on" or "off", var text] || !Guid.TryParse(text, out var number)) return SetupResult.Failed;
        var device = number.ToString("B");
        try { return arguments[1] == "on" ? SwitchOn(device) : SwitchOff(device); }
        catch (Exception e)
        {
            Log.Write($"Could not switch the amplifier {arguments[1]} for {device}: {e}");
            return SetupResult.Failed;
        }
    }

    // Tries the places one after the other, until the engine reports that it really works for this device.
    static SetupResult SwitchOn(string device)
    {
        if (EqualizerApo.IsAttached(device)) return SetupResult.Done;
        InstallEngine();
        try
        {
            var likely = LikelyPlaces(device);
            (int First, int Second)? secondBest = null;
            foreach (var places in new[] { likely, Usual, ForCombined, Old }.Distinct())
            {
                Attach(device, places);
                RestartSound();
                var (works, complete) = Check(device);
                var outcome = complete ? "works" : works ? "works, but not together with the effects of the device" : "not used by Windows";
                Log.Write($"Amplifier for {device} in places {places.First} and {places.Second}: {outcome}");
                if (complete) return SetupResult.Done;
                if (works) secondBest ??= places;
                Detach(device);
            }
            // Better than nothing: the amplifier works, but an effect that the device had before doesn't.
            if (secondBest is { } chosen)
            {
                Attach(device, chosen);
                RestartSound();
                return SetupResult.Done;
            }
        }
        catch
        {
            // Halfway is worse than not at all: everything goes back to how it was.
            SwitchOff(device);
            throw;
        }
        SwitchOff(device);
        return SetupResult.Unsupported;
    }

    static SetupResult SwitchOff(string device)
    {
        Detach(device);
        if (AnyDeviceLeft()) RestartSound();
        else RemoveEngine();
        Log.Write($"The amplifier was removed from {device}");
        return SetupResult.Done;
    }

    // The engine file that Windows knows now, or nothing. It can also belong to Equalizer APO itself, if the user
    // has that; it is then used as it is, and never removed.
    static string? EngineInUse()
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Classes\CLSID\{EqualizerApo.Parts[0]}\InprocServer32");
        return key?.GetValue(null) is string file && File.Exists(file) ? file : null;
    }

    static bool EngineIsOurs => EngineInUse()?.StartsWith(Home + @"\", StringComparison.OrdinalIgnoreCase) == true;

    // WARNING: copies program files that Windows' sound service will run, and changes settings for the whole PC.
    // Only the exact files named above are accepted, and RemoveEngine undoes everything.
    static void InstallEngine()
    {
        if (EngineInUse() != null) return;
        var settings = Path.Combine(Home, "config");
        Directory.CreateDirectory(settings);
        foreach (var (name, fingerprint) in Files)
        {
            // Checked and written from memory, so that the file can't be exchanged in between.
            var content = File.ReadAllBytes(Path.Combine(Supplied, name));
            if (!Convert.ToHexString(SHA256.HashData(content)).Equals(fingerprint, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"The file {name} in the folder 'engine' is damaged or was changed.");
            File.WriteAllBytes(Path.Combine(Home, name), content);
        }
        // The licence asks that its text and the origin of the engine stay with it.
        foreach (var name in new[] { "License.txt", "README.txt" })
            if (File.Exists(Path.Combine(Supplied, name))) File.Copy(Path.Combine(Supplied, name), Path.Combine(Home, name), true);

        // The amplifier and equalizer are changed without administrator rights, so everyone may write in the folder with
        // their settings. The program files beside it stay protected.
        var main = Path.Combine(settings, "config.txt");
        if (!File.Exists(main)) File.WriteAllText(main, "# Settings of the amplifier and equalizer in Sound Picker.\r\n");
        var folder = new DirectoryInfo(settings);
        var rights = folder.GetAccessControl();
        rights.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.Modify,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        folder.SetAccessControl(rights);

        using (var key = Registry.LocalMachine.CreateSubKey(EngineKey))
        {
            // Tells the engine where its settings are.
            key.SetValue("InstallPath", Home);
            key.SetValue("ConfigPath", settings);
            key.SetValue("EnableTrace", "false");
            // WARNING: Windows normally accepts only engines signed by Microsoft's partners, and this one isn't.
            // This setting makes it accept others too. It is noted that we changed it, so that it can be put back.
            using var sound = Registry.LocalMachine.CreateSubKey(SoundKey);
            if (sound.GetValue(ProtectionValue) is not 1)
            {
                key.SetValue(ProtectionChanged, 1);
                sound.SetValue(ProtectionValue, 1);
            }
        }
        // Lets the engine introduce itself to Windows.
        RunTool("regsvr32.exe", $"/s \"{Path.Combine(Home, EngineFile)}\"");
        Log.Write("The engine of the amplifier was installed");
    }

    // WARNING: deletes the engine and the settings that belong to it. Only our own copy is touched, and only the files
    // that were installed. The folder with the user's amplifier and equalizer settings stays, for a next time.
    static void RemoveEngine()
    {
        if (!EngineIsOurs) { RestartSound(); return; }
        RunTool("regsvr32.exe", $"/u /s \"{Path.Combine(Home, EngineFile)}\"");
        using (var key = Registry.LocalMachine.OpenSubKey(EngineKey))
            if (key?.GetValue(ProtectionChanged) is 1)
            {
                using var sound = Registry.LocalMachine.CreateSubKey(SoundKey);
                sound.DeleteValue(ProtectionValue, false);
            }
        Registry.LocalMachine.DeleteSubKeyTree(EngineKey, false);
        RestartSound(); // until then Windows still uses the files
        foreach (var name in Files.Keys.Concat(["License.txt", "README.txt"]))
            for (var attempt = 1; ; attempt++)
                try { File.Delete(Path.Combine(Home, name)); break; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // The sound service may need a moment to let go. A file that stays behind does no harm.
                    if (attempt == 10) { Log.Write($"Could not delete {name}: {e.Message}"); break; }
                    Thread.Sleep(300);
                }
        Log.Write("The engine of the amplifier was removed");
    }

    // Opens the list of effects of a device. Administrators may change what is in it but not add lists, so exactly
    // those rights are asked for; asking for more would be refused.
    static RegistryKey? OpenEffects(string device) => Registry.LocalMachine.OpenSubKey($@"{OutputsKey}\{device}\FxProperties",
        RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.ReadKey | RegistryRights.SetValue);

    static bool IsPart(object? value) => value is string text && EqualizerApo.Parts.Contains(text, StringComparer.OrdinalIgnoreCase);

    // The places that will probably work: the ones the driver uses, or else those for newer drivers. On Bluetooth
    // devices that Windows 11 combines, place 7 doesn't work, so 6 is used.
    static (int First, int Second) LikelyPlaces(string device)
    {
        using var effects = OpenEffects(device);
        using var properties = Registry.LocalMachine.OpenSubKey($@"{OutputsKey}\{device}\Properties");
        bool Has(params int[] places) => places.Any(p => effects?.GetValue(Place(p)) != null);
        return Has(1, 2) && !Has(5, 6, 7, 13, 14, 15) ? Old : properties?.GetValue(Combined) != null ? ForCombined : Usual;
    }

    // WARNING: changes which sound effects Windows uses for a device. What was there before is written down first, in
    // the form that the engine expects: it keeps running those effects too, and Detach puts them back.
    static void Attach(string device, (int First, int Second) places)
    {
        using var effects = OpenEffects(device) ?? throw new InvalidOperationException("This device has no list of sound effects.");
        var before = Places.ToDictionary(p => p, p => effects.GetValue(Place(p)) as string ?? Nothing);
        var (first, second) = places;
        var old = places == Old;

        // The effects that the engine must keep running itself, because it takes their places.
        var (one, two) = (before[first], before[second]);
        // A driver may use the older places while the engine takes the newer ones, or the other way round.
        if (one == Nothing && two == Nothing) (one, two) = old ? (before[5], before[6]) : (before[1], before[2]);

        using (var notes = Registry.LocalMachine.CreateSubKey($@"{DevicesKey}\{device}"))
        {
            foreach (var (place, effect) in before) notes.SetValue(Place(place), effect);
            notes.SetValue("PreMixChild", one == Nothing ? "" : one);
            notes.SetValue("PostMixChild", two == Nothing ? "" : two);
            notes.SetValue("AllowSilentBufferModification", "false");
            notes.SetValue("Version", "2");
            notes.SetValue(Added, old ? [] : new[] { first, second }.Select(Kinds).Where(k => effects.GetValue(k) == null).ToArray());
            if (effects.GetValue(EffectsOff) is int off) notes.SetValue(WereOff, off);

            foreach (var kinds in (string[])notes.GetValue(Added)!) effects.SetValue(kinds, new[] { AllKinds }, RegistryValueKind.MultiString);
        }
        // Windows ignores the older places if a newer one is filled, so only one of the two groups may stay.
        foreach (var place in old ? new[] { 5, 6, 7 } : [1, 2]) effects.DeleteValue(Place(place), false);
        effects.DeleteValue(EffectsOff, false); // otherwise Windows would skip the engine
        effects.SetValue(Place(first), EqualizerApo.Parts[0]);
        effects.SetValue(Place(second), EqualizerApo.Parts[1]);
    }

    // WARNING: puts back the sound effects that a device had before Attach, from the notes made then.
    static void Detach(string device)
    {
        using (var notes = Registry.LocalMachine.OpenSubKey($@"{DevicesKey}\{device}"))
        using (var effects = OpenEffects(device))
            if (effects != null)
            {
                foreach (var place in Places)
                {
                    var before = notes?.GetValue(Place(place)) as string;
                    // Without a note, only our own parts are taken out.
                    if (before == Nothing || (before == null && IsPart(effects.GetValue(Place(place))))) effects.DeleteValue(Place(place), false);
                    else if (before != null) effects.SetValue(Place(place), before);
                }
                foreach (var kinds in notes?.GetValue(Added) as string[] ?? []) effects.DeleteValue(kinds, false);
                if (notes?.GetValue(WereOff) is int off) effects.SetValue(EffectsOff, off);
            }
        Registry.LocalMachine.DeleteSubKeyTree($@"{DevicesKey}\{device}", false);
    }

    static bool AnyDeviceLeft()
    {
        using var devices = Registry.LocalMachine.OpenSubKey(DevicesKey);
        return devices?.SubKeyCount > 0;
    }

    // WARNING: restarts the sound service of Windows, because it reads the list of effects only when it starts.
    // All sound stops for a few seconds, and some programs have to be told to play again.
    static void RestartSound() => RunTool(
        @"WindowsPowerShell\v1.0\powershell.exe", "-NoProfile -NonInteractive -Command \"Restart-Service Audiosrv -Force -ErrorAction Stop\"");

    // Runs a tool of Windows without a window. The full path is given, so that no other program can take its place.
    static void RunTool(string tool, string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, tool), arguments)
            { UseShellExecute = false, CreateNoWindow = true })!;
        if (!process.WaitForExit(60_000)) throw new TimeoutException($"{tool} did not finish.");
        if (process.ExitCode != 0) throw new InvalidOperationException($"{tool} reported problem {process.ExitCode}.");
    }

    // Opens the device for a moment, as if to play something, and asks the engine which of its parts have started.
    // Nothing is heard. "Works" means that the second part runs, which does the amplifying. "Complete" means that
    // the first part and the effects that the device had before run as well.
    static (bool Works, bool Complete) Check(string device)
    {
        // The engine sends its reports to a pipe (a private channel between programs) if this setting names one.
        const string setting = "DeviceTestPipeName";
        var pipe = $"SoundPicker-{Guid.NewGuid():N}";
        HashSet<string> started = [], needed = ["PreMix Initialize", "PostMix Initialize"];
        using (var notes = Registry.LocalMachine.OpenSubKey($@"{DevicesKey}\{device}"))
        {
            if (notes?.GetValue("PreMixChild") is string { Length: > 0 }) needed.Add("PreMix ChildAPO");
            if (notes?.GetValue("PostMixChild") is string { Length: > 0 }) needed.Add("PostMix ChildAPO");
        }
        using var stop = new CancellationTokenSource();
        var listening = Listen(pipe, device, started, stop.Token);
        using var key = Registry.LocalMachine.CreateSubKey(EngineKey);
        key.SetValue(setting, pipe);
        try
        {
            // Shortly after the restart Windows may not be ready yet, so the device is opened several times.
            for (var attempt = 0; attempt < 8; attempt++)
            {
                TryOpen("{0.0.0.00000000}." + device);
                lock (started) if (needed.IsSubsetOf(started)) return (true, true);
            }
            lock (started) return (started.Contains("PostMix Initialize"), false);
        }
        finally
        {
            key.DeleteValue(setting, false);
            stop.Cancel();
            listening.Wait(2000);
        }
    }

    // Receives the reports of the engine, such as "PostMix Initialize", and collects those about one device.
    static async Task Listen(string pipe, string device, HashSet<string> started, CancellationToken stop)
    {
        // The engine runs under the account of the sound service, which may write here; administrators may do everything.
        var rights = new PipeSecurity();
        rights.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalServiceSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        rights.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));
        NamedPipeServerStream Open() =>
            NamedPipeServerStreamAcl.Create(pipe, PipeDirection.In, 10, PipeTransmissionMode.Message, PipeOptions.Asynchronous, 0, 0, rights);

        // Every report comes over a connection of its own. The next one is opened first, so that none is missed.
        var current = Open();
        try
        {
            while (true)
            {
                await current.WaitForConnectionAsync(stop).ConfigureAwait(false);
                var next = Open();
                try
                {
                    var content = new byte[1024];
                    var length = await current.ReadAsync(content, stop).ConfigureAwait(false);
                    using var report = JsonDocument.Parse(Encoding.UTF8.GetString(content, 0, length));
                    string Read(string name) => report.RootElement.GetProperty(name).GetString() ?? "";
                    if (Read("deviceGuid").Equals(device, StringComparison.OrdinalIgnoreCase))
                        lock (started) started.Add($"{Read("stage")} {Read("phase")}");
                }
                catch (Exception e) when (e is IOException or JsonException or KeyNotFoundException) { Log.Write($"A report of the engine could not be read: {e.Message}"); }
                finally { current.Dispose(); current = next; }
            }
        }
        catch (OperationCanceledException) { }
        finally { current.Dispose(); }
    }

    // Opens a device for half a second without playing anything. Windows starts its effects then.
    static void TryOpen(string id)
    {
        IAudioClient? client = null;
        var format = IntPtr.Zero;
        try
        {
            client = AudioDevices.Activate<IAudioClient>(id);
            if (client != null)
            {
                var session = Guid.Empty;
                client.GetMixFormat(out format);
                client.Initialize(0, 0, 1_000_000, 0, format, ref session); // 0.1 seconds
                client.Start();
            }
            Thread.Sleep(500);
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            Log.Write($"The device could not be opened yet: {e.Message}");
            Thread.Sleep(500);
        }
        finally
        {
            Marshal.FreeCoTaskMem(format);
            AudioDevices.Free(client);
        }
    }
}
