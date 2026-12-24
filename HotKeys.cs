// Makes Alt+1 to Alt+9 and Alt+~ work in every program, without opening the menu.

using System.Runtime.InteropServices;

namespace SoundPicker;

// Asks Windows to report these keys. Windows does the listening, so this costs nothing while idle.
public class HotKeys : NativeWindow, IDisposable
{
    const int KeyPressed = 0x0312, Alt = 1, NoRepeat = 0x4000;
    readonly Action<int> _pressed;

    // The number that stands for Alt+~, the key to the left of the 1.
    public const int Mute = 0;

    // Key combinations that could not be used because another program already uses them.
    public List<string> Taken { get; } = [];

    // "pressed" receives the number, 1 to 9, or Mute.
    public HotKeys(Action<int> pressed)
    {
        _pressed = pressed;
        CreateHandle(new CreateParams());
        // The key left of the 1 has position 0x29 on every keyboard, but its code depends on the language.
        if (!RegisterHotKey(Handle, Mute, Alt | NoRepeat, MapVirtualKey(0x29, 1))) Taken.Add("Alt+~");
        for (var number = 1; number <= 9; number++)
            if (!RegisterHotKey(Handle, number, Alt | NoRepeat, (int)Keys.D0 + number)) Taken.Add($"Alt+{number}");
        if (Taken.Count > 0) Log.Write($"Used by another program: {string.Join(", ", Taken)}");
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == KeyPressed) _pressed((int)message.WParam);
        else base.WndProc(ref message);
    }

    // Gives the keys back to other programs.
    public void Dispose()
    {
        for (var number = Mute; number <= 9; number++) UnregisterHotKey(Handle, number);
        DestroyHandle();
    }

    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")] static extern int MapVirtualKey(int code, int kind);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, int modifiers, int key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
}
