using System.IO;
using NAudio.Vorbis;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace DeadTint.Core;

public sealed record Pcm(short[] Samples, int Rate, int Channels)
{
    public double Seconds => (double)Samples.Length / Channels / Rate;
    public byte[] Bytes() { var b = new byte[Samples.Length * 2]; Buffer.BlockCopy(Samples, 0, b, 0, b.Length); return b; }
}

public static class Audio
{
    public const int Rate = 44100;
    public const double MaxSeconds = 10;

    /// <summary>Decode, trim and pitch a user file. Volume is applied by the game event, or by <see cref="WithVolume"/> for previews.</summary>
    public static Pcm Prepare(HitSound s) => Prepare(s, s.Files.FirstOrDefault() ?? throw new InvalidOperationException("No sound file chosen"));
    public static Pcm Prepare(HitSound s, string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException($"Sound file not found: {path}");
        using var reader = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".ogg" => (WaveStream)new VorbisWaveReader(path),
            ".wav" or ".mp3" => new AudioFileReader(path),
            _ => throw new NotSupportedException("Use an OGG, WAV or MP3 file"),
        };
        var src = reader.ToSampleProvider();
        int ch = src.WaveFormat.Channels, rate = src.WaveFormat.SampleRate;
        var raw = new List<float>(); var buf = new float[rate * ch];
        for (int n; (n = src.Read(buf.AsSpan())) > 0 && raw.Count < rate * ch * 60;) raw.AddRange(buf.AsSpan(0, n));

        // Mono: the game positions and mixes these itself.
        var mono = new float[raw.Count / ch];
        for (var i = 0; i < mono.Length; i++) { var t = 0f; for (var c = 0; c < ch; c++) t += raw[i * ch + c]; mono[i] = t / ch; }
        if (s.TrimSilence)
        {
            var first = Array.FindIndex(mono, x => Math.Abs(x) > .01f);
            if (first > 0) mono = mono[Math.Max(0, first - rate / 1000)..];
            // The game cuts a hit sound off at the next hit, so a slow build-up would never get loud enough to hear. Start where it does.
            int step = rate / 100, late = 0; var level = Levels(mono, step); if (level.Length > 0) late = Array.FindIndex(level, x => x >= level.Max() * .25f) * step;
            if (late > rate * 3 / 100)
            {
                var fade = rate / 200; mono = mono[(late - fade)..];
                for (var i = 0; i < fade; i++) mono[i] *= (float)i / fade;
            }
        }
        if (mono.Length == 0) throw new InvalidDataException("That sound file is empty");

        // Higher pitch = played faster, like a sampler. Resampling handles both rate and pitch.
        var speed = Math.Pow(2, Math.Clamp(s.Semitones, -12, 12) / 12.0);
        var virtualRate = (int)Math.Round(rate * speed);
        float[] res;
        if (virtualRate == Rate) res = mono;
        else
        {
            var rs = new WdlResamplingSampleProvider(new Buffered(mono, virtualRate), Rate);
            var o = new List<float>(); var b2 = new float[Rate];
            for (int n; (n = rs.Read(b2.AsSpan())) > 0;) o.AddRange(b2.AsSpan(0, n));
            res = [.. o];
        }
        if (res.Length > Rate * MaxSeconds) res = res[..(int)(Rate * MaxSeconds)];
        var peak = res.Max(Math.Abs); var g = peak > .0001f ? .97f / peak : 1; // quiet recordings come out as loud as the rest
        return new([.. res.Select(x => (short)Math.Round(x * g * 32767))], Rate, 1);
    }

    static float[] Levels(float[] x, int step)
    {
        var o = new float[(x.Length + step - 1) / step];
        for (var i = 0; i < o.Length; i++) { var part = x.AsSpan(i * step, Math.Min(step, x.Length - i * step)); var sum = 0f; foreach (var v in part) sum += v * v; o[i] = MathF.Sqrt(sum / step); }
        return o;
    }

    /// <summary>The sound as it goes into the pack. Soft ones are raised towards the level of the game's own hit sounds. Volumes under 100% are left to the game event, unless <paramref name="preview"/> is set.</summary>
    public static Pcm Finish(HitSound s, string path, bool preview = false)
    {
        var p = Prepare(s, path); var loud = Levels([.. p.Samples.Select(v => v / 32768f)], p.Rate / 40).DefaultIfEmpty(0).Max();
        var boost = loud > .001f ? Math.Clamp(HitLevel / loud, 1, 2) : 1;
        p = WithVolume(p, (int)Math.Min(Math.Max(200, s.Volume), Math.Max(100, s.Volume) * boost));
        return preview && s.Volume < 100 ? WithVolume(p, s.Volume) : p;
    }
    const float HitLevel = .4f; // the game's headshot sound: -7 to -8 dB over its loudest 25 ms

    /// <summary>Every sound in the game is an MP3, so ours have to be as well. Uses the encoder that comes with Windows.</summary>
    public static (byte[] Data, int Samples) Mp3(Pcm p)
    {
        using var ms = new MemoryStream();
        try
        {
            NAudio.MediaFoundation.MediaFoundationApi.Startup();
            // A little silence at the end, because the encoder drops a part that does not fill a whole frame.
            byte[] pcm = [.. p.Bytes(), .. new byte[Frame * 2 * p.Channels * 2]];
            MediaFoundationEncoder.EncodeToMp3(new RawSourceWaveStream(new MemoryStream(pcm), new WaveFormat(p.Rate, 16, p.Channels)), ms, 128000);
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException) { throw new InvalidOperationException("Windows could not convert the sound to MP3. On Windows N editions, install the free Media Feature Pack.", e); }
        var d = ms.ToArray(); var at = 0; if (d.Length > 10 && d[0] == 'I' && d[1] == 'D' && d[2] == '3') at = 10 + (d[6] << 21 | d[7] << 14 | d[8] << 7 | d[9]); // tags are not sound
        var start = at; var frames = 0;
        while (at + 4 <= d.Length && FrameSize(d.AsSpan(at)) is > 0 and var size && at + size <= d.Length) { at += size; frames++; }
        if (frames == 0) throw new InvalidDataException("The converted sound is empty"); return (d[start..at], frames * Frame);
    }
    const int Frame = 1152; static readonly int[] Kbps = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];
    /// <summary>Bytes in an MPEG-1 layer 3 frame at 44.1 kHz, or 0 when it is something else.</summary>
    static int FrameSize(ReadOnlySpan<byte> h) => h[0] != 0xFF || (h[1] & 0xFE) != 0xFA || h[2] >> 4 is 0 or 15 || (h[2] >> 2 & 3) != 0 ? 0 : 144000 * Kbps[h[2] >> 4] / Rate + (h[2] >> 1 & 1);

    const float Ceiling = .97f;
    /// <summary>Above 100% the peaks are held back smoothly while everything else gets louder, so nothing is cut off.</summary>
    public static Pcm WithVolume(Pcm p, int percent)
    {
        if (percent == 100) return p; var g = percent / 100f; if (percent < 100) return p with { Samples = [.. p.Samples.Select(x => (short)Math.Round(x * g))] };
        int look = p.Rate / 500, n = p.Samples.Length; var release = 1 - MathF.Exp(-1f / (p.Rate * .015f));
        var need = new float[n]; for (var i = 0; i < n; i++) need[i] = Math.Min(1, Ceiling * 32767 / Math.Max(1, Math.Abs(p.Samples[i] * g)));
        // Lowest gain needed in the next 2 ms, slow to recover, then averaged. No step in between can go over the ceiling.
        var hold = new float[n]; var ahead = new LinkedList<int>(); var next = 0; var last = 1f;
        for (var i = 0; i < n; i++)
        {
            for (; next < n && next < i + look; next++) { while (ahead.Last is { } l && need[l.Value] >= need[next]) ahead.RemoveLast(); ahead.AddLast(next); }
            while (ahead.First!.Value < i) ahead.RemoveFirst();
            last = i == 0 ? need[ahead.First.Value] : Math.Min(need[ahead.First.Value], last + (1 - last) * release); hold[i] = last;
        }
        var o = new short[n]; var sum = hold.Length > 0 ? (double)hold[0] * look : 0;
        for (var i = 0; i < n; i++) { sum += hold[i] - hold[Math.Max(0, i - look)]; o[i] = (short)Math.Clamp(Math.Round(p.Samples[i] * g * (sum / look)), -32767, 32767); }
        return p with { Samples = o };
    }

    sealed class Buffered(float[] data, int rate) : ISampleProvider
    {
        int pos;
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(rate, 1);
        public int Read(Span<float> o) { var n = Math.Min(o.Length, data.Length - pos); data.AsSpan(pos, n).CopyTo(o); pos += n; return n; }
    }
}
