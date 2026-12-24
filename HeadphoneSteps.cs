// Turns the volume steps that Bluetooth headphones choose themselves (often about 6%) into the
// levels used by the volume keys. Headphones don't send key presses; they report a new volume.

namespace SoundPicker;

public class HeadphoneSteps(float percent)
{
    // The mark that Windows puts on volume changes made by a Bluetooth device. It is not documented;
    // it was the same for the different brands of headphones tested.
    public static readonly Guid Bluetooth = new("0de6c1af-c506-4e60-bd8c-f3b00097de2a");

    // Some headphones report a press twice, up to about 40 milliseconds apart, and the second report
    // undoes the correction. A repeat within this many milliseconds is not a new press.
    const int RepeatTime = 150, MostRepeats = 3;

    float _volume = percent; // where the volume is, or is about to be set
    float _set = percent;    // the volume last set by a program
    float _pressed = -100;   // the volume reported for the last press
    long _pressedAt;
    int _repeats;

    // Takes in a reported volume. Returns the level it should be corrected to, or nothing if it
    // wasn't a button press. "wanted" is whether the user wants the larger steps at all,
    // and "time" is a clock in milliseconds.
    public int? Read(float now, bool fromBluetooth, bool wanted, long time)
    {
        if (!fromBluetooth)
        {
            _volume = _set = now;
            return null;
        }
        // The headphones confirm every volume a program sets; that is not a press.
        if (Math.Abs(now - _set) <= 1) return null;
        // Sets the same level again. The limit makes sure this can never go on without end.
        if (wanted && Math.Abs(now - _pressed) <= 1 && time - _pressedAt < RepeatTime)
            return ++_repeats <= MostRepeats ? (int)_volume : null;
        var change = now - _volume;
        // A large jump is the headphones restoring their own volume, for example after connecting.
        if (!wanted || Math.Abs(change) is <= 1 or > 12)
        {
            _volume = _set = now;
            return null;
        }
        var level = VolumeKeys.NextLevel((int)Math.Round(_volume), change > 0);
        _volume = level;
        (_pressed, _pressedAt, _repeats) = (now, time, 0);
        return level;
    }
}
