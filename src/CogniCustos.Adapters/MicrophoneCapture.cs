using CogniCustos.Core;
using NAudio.Wave;

namespace CogniCustos.Adapters;

/// <summary>
/// Design 29, R6: the default recording device through NAudio's WaveInEvent, 16 kHz, 16-bit, mono, 100 ms buffers,
/// handed on in 20 ms frames of floats. The sound stays in memory; nothing is written to disk.
/// </summary>
public sealed class MicrophoneCapture : IAudioSource
{
    private WaveInEvent? _wave;
    private readonly List<float> _carry = new(SpeechGate.FrameSamples);

    /// <summary>T1: false when Windows lists no recording device.</summary>
    public static bool HasDevice
    {
        get
        {
            try
            {
                return WaveInEvent.DeviceCount > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    public void Start(Action<float[]> frame)
    {
        _wave = new WaveInEvent { WaveFormat = new WaveFormat(SpeechGate.SampleRate, 16, 1), BufferMilliseconds = 100 };
        _wave.DataAvailable += (_, e) =>
        {
            for (var i = 0; i + 1 < e.BytesRecorded; i += 2)
            {
                _carry.Add(BitConverter.ToInt16(e.Buffer, i) / 32768f);
                if (_carry.Count == SpeechGate.FrameSamples)
                {
                    frame(_carry.ToArray());
                    _carry.Clear();
                }
            }
        };
        _wave.StartRecording();
    }

    public void Stop()
    {
        try
        {
            _wave?.StopRecording();
        }
        catch (Exception)
        {
            // already stopped or the device went away
        }
    }

    public void Dispose()
    {
        Stop();
        _wave?.Dispose();
        _wave = null;
    }
}
