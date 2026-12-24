// Handles the volume keys on the keyboard: up and down move in larger steps (0, 10, 20, 30
// and so on to 100%), and the mute key turns the sound off and on.

using System.Runtime.InteropServices;

namespace SoundPicker;

// Asks Windows to hand the volume up, volume down and mute keys to this program instead of using them itself.
// Only these three keys are affected, and nothing runs until one of them is pressed.
public class VolumeKeys : NativeWindow, IDisposable
{
    const int KeyPressed = 0x0312, NoRepeat = 0x4000;
    static readonly Keys[] Used = [Keys.VolumeDown, Keys.VolumeUp, Keys.VolumeMute];
    // A key that is held down repeats about 30 times a second, which would jump to full volume
    // almost at once. At most one step is made in this many milliseconds.
    const int StepGap = 80;
    readonly Action<Keys> _pressed;
    int _lastStep = Environment.TickCount - StepGap;

    // Whether another program already uses one of the keys, so that they can't be used here.
    public bool Taken { get; }

    // "pressed" receives the key: VolumeUp, VolumeDown or VolumeMute.
    public VolumeKeys(Action<Keys> pressed)
    {
        _pressed = pressed;
        CreateHandle(new CreateParams());
        // Holding the mute key must not switch the sound off and on again and again.
        foreach (var key in Used)
            if (!RegisterHotKey(Handle, (int)key, key == Keys.VolumeMute ? NoRepeat : 0, (int)key)) Taken = true;
        if (!Taken) return;
        // With only some of the keys, up and down could move in different steps.
        Release();
        Log.Write("The volume keys are used by another program");
    }

    static readonly int[] Levels = [0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100];

    // The next level above or below a volume. Some Bluetooth devices round the volume, for example
    // from 10 to 11, so a volume within 2 of a level counts as that level. Otherwise a key could get stuck.
    public static int NextLevel(int percent, bool up)
    {
        foreach (var level in Levels)
            if (Math.Abs(percent - level) <= 2) percent = level;
        return up ? Levels.FirstOrDefault(l => l > percent, 100) : Levels.LastOrDefault(l => l < percent, 0);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg != KeyPressed) { base.WndProc(ref message); return; }
        var key = (Keys)(int)message.WParam;
        if (key == Keys.VolumeMute) { _pressed(key); return; }
        // The moment the key was pressed, which can be earlier than now if the program was busy.
        var time = GetMessageTime();
        if (unchecked(time - _lastStep) < StepGap) return;
        _lastStep = time;
        _pressed(key);
    }

    void Release()
    {
        foreach (var key in Used) UnregisterHotKey(Handle, (int)key);
    }

    // Gives the keys back to Windows, which then uses its own steps of 2 again.
    public void Dispose()
    {
        Release();
        DestroyHandle();
    }

    [DllImport("user32.dll")] static extern int GetMessageTime();
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, int modifiers, int key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
}
