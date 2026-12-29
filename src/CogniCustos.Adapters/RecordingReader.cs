using CogniCustos.Core;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace CogniCustos.Adapters;

/// <summary>
/// Design 47, 3-7 (R2): a recording file (wav, mp3, m4a) as 16 kHz mono frames. Plain wav is read by NAudio itself, the rest by
/// the decoders that are part of Windows (Media Foundation). Read piece by piece; nothing is written to disk.
/// </summary>
public sealed class RecordingReader : ILectureAudio
{
    public static readonly IReadOnlySet<string> Extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".wav", ".mp3", ".m4a" };

    private readonly string _path;

    /// <summary>Opens the file once to read its length; throws what the decoder says when it cannot be read.</summary>
    public RecordingReader(string path)
    {
        _path = path;
        using var wave = Open();
        Seconds = wave.TotalTime.TotalSeconds;
    }

    public double Seconds { get; }

    public static bool IsRecording(string path) => Extensions.Contains(Path.GetExtension(path));

    public IEnumerable<float[]> Frames()
    {
        using var wave = Open();
        ISampleProvider sound = wave.ToSampleProvider();
        if (sound.WaveFormat.Channels > 1) sound = new Mono(sound);
        if (sound.WaveFormat.SampleRate != SpeechGate.SampleRate) sound = new WdlResamplingSampleProvider(sound, SpeechGate.SampleRate);
        var buffer = new float[SpeechGate.FrameSamples * 50]; // one second
        var filled = 0;
        while (true)
        {
            var read = sound.Read(buffer, filled, buffer.Length - filled);
            filled += read;
            var whole = filled / SpeechGate.FrameSamples;
            for (var i = 0; i < whole; i++) yield return buffer.AsSpan(i * SpeechGate.FrameSamples, SpeechGate.FrameSamples).ToArray();
            var used = whole * SpeechGate.FrameSamples;
            Array.Copy(buffer, used, buffer, 0, filled - used);
            filled -= used;
            if (read == 0) yield break;
        }
    }

    private WaveStream Open()
    {
        if (Path.GetExtension(_path).Equals(".wav", StringComparison.OrdinalIgnoreCase))
        {
            var wav = new WaveFileReader(_path);
            if (wav.WaveFormat.Encoding is WaveFormatEncoding.Pcm or WaveFormatEncoding.IeeeFloat or WaveFormatEncoding.Extensible) return wav;
            wav.Dispose(); // a compressed wav: Windows' decoder
        }

        // the float output keeps the reader and the resampler in one number format
        return new MediaFoundationReader(_path, new MediaFoundationReader.MediaFoundationReaderSettings { RequestFloatOutput = true });
    }

    /// <summary>All channels averaged (NAudio's own needs exactly two).</summary>
    private sealed class Mono(ISampleProvider source) : ISampleProvider
    {
        private float[] _in = [];

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 1);

        public int Read(float[] buffer, int offset, int count)
        {
            var channels = source.WaveFormat.Channels;
            if (_in.Length < count * channels) _in = new float[count * channels];
            var read = source.Read(_in, 0, count * channels) / channels;
            for (var i = 0; i < read; i++)
            {
                float sum = 0;
                for (var c = 0; c < channels; c++) sum += _in[i * channels + c];
                buffer[offset + i] = sum / channels;
            }

            return read;
        }
    }
}
