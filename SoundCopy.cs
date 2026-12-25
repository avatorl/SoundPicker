// Plays the sound of one device on a second one too, for example for two headsets. Windows itself can only
// play to one device, so this file reads a digital copy of what plays there ("loopback") and sends it on.
// No microphone is involved and nothing is stored.

using System.Runtime.InteropServices;

namespace SoundPicker;

public class SoundCopy : IDisposable
{
    const int Loopback = 0x20000, ByEvent = 0x40000, AdjustableSpeed = 0x100000, Convert = unchecked((int)0x88000000);
    const int SilentPacket = 2; // Windows marks a packet without sound with this
    // How much sound is kept in stock for the second device. Less gives gaps, more gives a longer delay.
    const float Stock = 0.04f;
    const int PauseAfter = 5; // seconds of silence, after which the second device may rest

    readonly Func<float> _strength;
    readonly Action _ended;
    readonly ManualResetEvent _stop = new(false);
    readonly Thread _thread;

    public string From { get; }
    public string To { get; }
    // How often the second device ran out of sound, for the log.
    public int Gaps { get; private set; }
    // Whether copying has stopped by itself.
    public bool HasEnded => _finished;
    volatile bool _finished;

    // Starts copying from one device to another, by device ID. "strength" tells how much PcVolume.cs lowers
    // the sound of the first device (1 = not at all), so that the copy can be made as loud as it was.
    // "ended" is called on another thread if copying stops by itself, for example when a device disappears.
    public SoundCopy(string from, string to, Func<float> strength, Action ended)
    {
        (From, To, _strength, _ended) = (from, to, strength, ended);
        _thread = new Thread(Run) { IsBackground = true, Name = "Sound copy" };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    void Run()
    {
        try { Copy(); }
        // A device that disappears halfway ends the copy; it is started again when the device is back.
        catch (Exception e) when (e is COMException or InvalidCastException) { Log.Write($"Copying the sound to a second device stopped: {e.Message}"); }
        _finished = true;
        if (!_stop.WaitOne(0)) _ended();
    }

    // Opens both devices and passes the sound on until it is stopped.
    void Copy()
    {
        // Asks Windows to run this thread on time, like other programs that play sound.
        var task = 0;
        var priority = Native.AvSetMmThreadCharacteristics("Audio", ref task);
        IAudioClient? source = null, target = null;
        var format = IntPtr.Zero;
        using var arrived = new AutoResetEvent(false);
        try
        {
            source = AudioDevices.Activate<IAudioClient>(From);
            target = AudioDevices.Activate<IAudioClient>(To);
            if (source == null || target == null) return; // one of them has just disconnected
            var session = Guid.Empty;
            // The first device decides the format; Windows converts it for the second one.
            source.GetMixFormat(out format);
            const long bufferTime = 2_000_000; // 0.2 seconds, in units of 100 nanoseconds
            source.Initialize(0, Loopback | ByEvent, bufferTime, 0, format, ref session);
            target.Initialize(0, Convert | AdjustableSpeed, bufferTime, 0, format, ref session);
            source.SetEventHandle(arrived.SafeWaitHandle.DangerousGetHandle());
            PassOn(source, target, format, arrived);
        }
        finally
        {
            Marshal.FreeCoTaskMem(format);
            AudioDevices.Free(source);
            AudioDevices.Free(target);
            if (priority != IntPtr.Zero) Native.AvRevertMmThreadCharacteristics(priority);
        }
    }

    void PassOn(IAudioClient source, IAudioClient target, IntPtr format, AutoResetEvent arrived)
    {
        int channels = Marshal.ReadInt16(format, 2), rate = Marshal.ReadInt32(format, 4);
        var reader = Service<IAudioCaptureClient>(source);
        var writer = Service<IAudioRenderClient>(target);
        var speed = Service<IAudioClockAdjustment>(target);
        target.GetBufferSize(out var room);
        var stock = (int)(rate * Stock);
        var samples = Array.Empty<float>();
        float average = stock;
        int silent = 0, sinceAdjusted = 0;
        var playing = false;

        source.Start();
        WaitHandle[] signals = [_stop, arrived];
        // Windows sends no signals while nothing plays, so waiting costs nothing.
        while (WaitHandle.WaitAny(signals, playing ? PauseAfter * 1000 : Timeout.Infinite) is var signal && signal != 0)
        {
            if (signal == WaitHandle.WaitTimeout) { Rest(); continue; }
            for (reader.GetNextPacketSize(out var next); next > 0; reader.GetNextPacketSize(out next))
            {
                reader.GetBuffer(out var data, out var count, out var flags, out _, out _);
                var length = count * channels;
                if (samples.Length < length) samples = new float[length];
                var part = samples.AsSpan(0, length);
                if ((flags & SilentPacket) != 0) part.Clear();
                else Marshal.Copy(data, samples, 0, length); // Windows always mixes in 32-bit decimal numbers
                reader.ReleaseBuffer(count);

                // Some devices keep sending silence; then the second one rests as well.
                silent = part.ContainsAnyExcept(0f) ? 0 : Math.Min(silent + count, rate * PauseAfter);
                if (silent >= rate * PauseAfter) { Rest(); continue; }
                Send(part, count);
            }
        }
        target.Stop();
        source.Stop();

        void Rest()
        {
            if (!playing) return;
            target.Stop();
            target.Reset();
            playing = false;
        }

        void Send(Span<float> part, int count)
        {
            target.GetCurrentPadding(out var waiting);
            if (!playing || waiting == 0)
            {
                // At the start, or after running dry, a little silence builds up the stock again.
                if (playing) Gaps++;
                writer.GetBuffer(stock, out _);
                writer.ReleaseBuffer(stock, SilentPacket);
                if (!playing) target.Start();
                (playing, waiting, average) = (true, stock, stock);
            }
            if (waiting + count > room) return; // far too much in stock, for example after the PC was very busy

            Louder(part);
            writer.GetBuffer(count, out var place);
            Marshal.Copy(samples, 0, place, part.Length);
            writer.ReleaseBuffer(count, 0);

            // No two devices run at exactly the same speed. About once a second the second one is made
            // slightly faster or slower (at most 0.2%, which nobody hears) to keep the stock the same.
            average += (waiting - average) * 0.02f;
            sinceAdjusted += count;
            if (sinceAdjusted < rate) return;
            sinceAdjusted = 0;
            speed.SetSampleRate(rate * (1 + Math.Clamp((average - stock) / rate * 0.1f, -0.002f, 0.002f)));
        }

        // Undoes what PcVolume.cs did to the sound of the first device.
        void Louder(Span<float> part)
        {
            var strength = _strength();
            if (strength is >= 1 or < 0.0001f) return;
            foreach (ref var sample in part) sample = Math.Clamp(sample / strength, -1, 1);
        }
    }

    // Asks Windows for one of the functions of an opened device.
    static T Service<T>(IAudioClient client) where T : class
    {
        var id = typeof(T).GUID;
        client.GetService(ref id, out var service);
        return (T)service;
    }

    public void Dispose()
    {
        _stop.Set();
        // Normally takes a few milliseconds. The signal object is left to .NET in case the thread still needs it.
        _thread.Join(1000);
    }
}
