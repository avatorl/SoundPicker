// Starts Sound Picker and makes sure that only one copy runs at a time.

namespace SoundPicker;

static class Program
{
    // Followed by the number of the copy that must close first, and the place of its settings window.
    public const string AfterCommand = "--after";

    // Returns 0, or for the copy that sets up the amplifier, how that went.
    [STAThread]
    static int Main(string[] arguments)
    {
        // A copy with administrator rights that only sets up the amplifier. It has no window and doesn't count as running.
        if (arguments.FirstOrDefault() == AmplifierSetup.Command) return (int)AmplifierSetup.Run(arguments);

        // Started by Chrome for its add-on: answers and ends, also while another copy is running.
        if (ChromeAddOn.IsAsking(arguments)) return ChromeAddOn.Answer();

        // Started again by the program itself: waits until the earlier copy has closed.
        if (arguments is [AfterCommand, var earlierCopy, ..] && int.TryParse(earlierCopy, out var number))
            try { using var earlier = System.Diagnostics.Process.GetProcessById(number); earlier.WaitForExit(10_000); }
            catch (ArgumentException) { } // it has closed already

        // This named signal is shared by all copies. If it already exists, a copy is running:
        // ask that one to open its menu, then quit.
        using var open = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\SoundPicker.OpenMenu", out var first);
        if (!first)
        {
            open.Set();
            return 0;
        }

        ChromeAddOn.Connect();
        ApplicationConfiguration.Initialize();
        try { Application.Run(new TrayApp(open, PlaceFrom(arguments))); }
        catch (Exception e)
        {
            Log.Write(e.ToString());
            MessageBox.Show("Sound Picker ran into a problem and has to close. Please start it again.\n\n"
                + $"Technical details are in {Log.FilePath}", "Sound Picker", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        return 0;
    }

    // Reads where the settings window was (left, top, width, height), or nothing if it wasn't open.
    static Rectangle? PlaceFrom(string[] arguments)
    {
        var numbers = arguments.Skip(2).Select(a => int.TryParse(a, out var n) ? n : 0).ToArray();
        return numbers is [var x, var y, > 0 and var width, > 0 and var height] ? new(x, y, width, height) : null;
    }
}
