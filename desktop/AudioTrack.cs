using NAudio.Wave;
using NAudio.Wave.SampleProviders;

sealed class AudioImportException(string message) : Exception(message);

// The output device pulls samples on a worker thread. Keep each clip in memory
// so a paused timer or a replacement alarm never leaves the source file locked.
sealed class AudioTrack : ISampleProvider, IDisposable
{
    readonly float[] samples;
    readonly bool loop;
    int position;
    WaveOutEvent? output;
    public WaveFormat WaveFormat { get; }
    public VolumeSampleProvider Gain { get; }

    public AudioTrack(string path, bool loop = false, bool importing = false)
    {
        this.loop = loop;
        using var source = File.OpenRead(path);
        if (importing && source.Length > 10 * 1024 * 1024)
            throw new AudioImportException("Выберите аудиофайл размером до 10 МБ.");
        using WaveStream reader = Path.GetExtension(path).ToLowerInvariant() switch {
            ".wav" => new WaveFileReader(source),
            ".mp3" => new Mp3FileReaderBase(source, format => new AcmMp3FrameDecompressor(format)),
            _ => throw new AudioImportException("Выберите файл WAV или MP3.")
        };
        var format = reader.WaveFormat;
        if (format.Channels is < 1 or > 2 || format.SampleRate is < 8000 or > 96000 ||
            format.Encoding is not (WaveFormatEncoding.Pcm or WaveFormatEncoding.IeeeFloat) ||
            format.BitsPerSample is not (8 or 16 or 24 or 32) ||
            format.BlockAlign * 8 != format.BitsPerSample * format.Channels || format.BlockAlign <= 0)
            throw new AudioImportException("Выберите WAV или MP3 с одним или двумя каналами и частотой от 8 до 96 кГц.");

        var input = reader.ToSampleProvider();
        WaveFormat = input.WaveFormat;
        long length = reader.Length / (format.BitsPerSample / 8);
        if (!loop) length = Math.Min(length, 30 * format.SampleRate * format.Channels);
        samples = new float[checked((int)length)];
        // Read in bounded blocks, including the last (possibly partial) MP3 frame.
        int total = 0;
        while (total < samples.Length) {
            int read = input.Read(samples, total, Math.Min(8192, samples.Length - total));
            if (read == 0) break;
            total += read;
        }
        if (total == 0 || total % format.Channels != 0 || Array.Exists(samples, s => !float.IsFinite(s)))
            throw new AudioImportException("Файл пуст или повреждён.");
        if (total < samples.Length) Array.Resize(ref samples, total);
        Gain = new VolumeSampleProvider(this);
    }

    public int Read(float[] buffer, int offset, int count)
    {
        int copied = 0;
        while (copied < count) {
            int n = Math.Min(samples.Length - position, count - copied);
            Array.Copy(samples, position, buffer, offset + copied, n);
            copied += n;
            position += n;
            if (position == samples.Length) {
                if (!loop) break;
                position = 0;
            }
        }
        return copied;
    }

    public void Play(int percent, bool silent, Action failed)
    {
        Gain.Volume = percent / 100f;
        if (silent) return;
        output = new WaveOutEvent { DesiredLatency = 120 };
        output.PlaybackStopped += (sender, e) => {
            if (output != sender) return;
            Dispose();
            if (e.Exception != null) failed();
        };
        output.Init(Gain.ToWaveProvider16());
        output.Play();
    }

    public void Dispose()
    {
        var device = output;
        output = null;
        device?.Dispose();
    }
}

