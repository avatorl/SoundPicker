// The general volume while two devices play the same sound: it changes both, and keeps the difference between them.

namespace SoundPicker;

// A volume that a slider or key can change: of one device, or of two together.
public interface IVolume : IDisposable
{
    int Percent { get; set; }
    bool Muted { get; set; }
}

// How loud the two devices are compared with each other: the louder one is 1. Kept for as long as both play,
// so that the difference comes back after the volume was turned down to 0.
public class VolumeBalance
{
    float _first = 1, _second = 1;
    (int First, int Second) _set = (-1, -1); // the volumes that this program set last

    // Notes a new difference when the user changed one of the devices. Bluetooth devices may round the
    // volume a little, and that doesn't count.
    public void Learn(int first, int second)
    {
        if (Math.Abs(first - _set.First) <= 2 && Math.Abs(second - _set.Second) <= 2) return;
        float louder = Math.Max(first, second);
        if (louder == 0) return; // at 0 there is no difference to see
        (_first, _second) = (first / louder, second / louder);
    }

    // The volumes of both devices for a general volume.
    public (int First, int Second) Share(int percent)
    {
        _set = ((int)Math.Round(percent * _first), (int)Math.Round(percent * _second));
        return _set;
    }
}

public class PairVolume(IVolume first, IVolume second, VolumeBalance balance) : IVolume
{
    // The general volume is that of the louder device.
    public int Percent
    {
        get
        {
            var (a, b) = (first.Percent, second.Percent);
            balance.Learn(a, b);
            return Math.Max(a, b);
        }
        set
        {
            balance.Learn(first.Percent, second.Percent);
            (first.Percent, second.Percent) = balance.Share(Math.Clamp(value, 0, 100));
        }
    }

    // Counts as muted only if nothing can be heard on either device.
    public bool Muted
    {
        get => first.Muted && second.Muted;
        set => (first.Muted, second.Muted) = (value, value);
    }

    public void Dispose()
    {
        first.Dispose();
        second.Dispose();
    }
}
