// Starts Sound Picker and makes sure that only one copy runs at a time.

namespace SoundPicker;

static class Program
{
    [STAThread]
    static void Main()
    {
        // This named signal is shared by all copies. If it already exists, a copy is running:
        // ask that one to open its menu, then quit.
        using var open = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\SoundPicker.OpenMenu", out var first);
        if (!first)
        {
            open.Set();
            return;
        }

        ApplicationConfiguration.Initialize();
        try { Application.Run(new TrayApp(open)); }
        catch (Exception e)
        {
            Log.Write(e.ToString());
            MessageBox.Show("Sound Picker ran into a problem and has to close. Please start it again.\n\n"
                + $"Technical details are in {Log.FilePath}", "Sound Picker", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
