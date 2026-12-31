using System.IO;
using System.Windows.Media;

namespace WinArcherPet.Audio;

public sealed class SoundEffects : IDisposable
{
    public enum SoundKind
    {
        BowRelease,
        ArrowStick,
        ArrowPop
    }

    private const int SampleRate = 44100;
    private const int PoolSizePerSound = 4;
    private const double DefaultVolume = 0.35;

    private readonly string _soundsDir;
    private readonly string _bowReleasePath;
    private readonly string _arrowStickPath;
    private readonly string _arrowPopPath;

    private MediaPlayer[]? _bowPlayers;
    private MediaPlayer[]? _stickPlayers;
    private MediaPlayer[]? _popPlayers;
    private int _bowIndex;
    private int _stickIndex;
    private int _popIndex;
    private long _lastFailureResetTicks;
    private bool _enabled;
    private bool _filesReady;
    private bool _disposed;

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value)
            {
                return;
            }

            _enabled = value;
            ResetPools();
        }
    }

    public SoundEffects()
    {
        _soundsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinArcherPet",
            "sounds");

        _bowReleasePath = Path.Combine(_soundsDir, "bow_release.wav");
        _arrowStickPath = Path.Combine(_soundsDir, "arrow_stick.wav");
        _arrowPopPath = Path.Combine(_soundsDir, "arrow_pop.wav");

        EnsureFilesExist();
    }

    public void PlayBowRelease()
    {
        if (!Enabled || _disposed)
        {
            return;
        }

        PlayFromPool(ref _bowPlayers, ref _bowIndex, _bowReleasePath);
    }

    public void PlayArrowStick()
    {
        if (!Enabled || _disposed)
        {
            return;
        }

        PlayFromPool(ref _stickPlayers, ref _stickIndex, _arrowStickPath);
    }

    public void PlayArrowPop()
    {
        if (!Enabled || _disposed)
        {
            return;
        }

        PlayFromPool(ref _popPlayers, ref _popIndex, _arrowPopPath);
    }

    public void ResetPools()
    {
        if (_disposed)
        {
            return;
        }

        ClosePool(_bowPlayers);
        ClosePool(_stickPlayers);
        ClosePool(_popPlayers);
        _bowPlayers = null;
        _stickPlayers = null;
        _popPlayers = null;
        _bowIndex = 0;
        _stickIndex = 0;
        _popIndex = 0;
    }

    private void OnPlayerMediaFailed(object? sender, ExceptionEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        long now = Environment.TickCount64;
        if (now - _lastFailureResetTicks < 1000)
        {
            return;
        }

        _lastFailureResetTicks = now;
        ResetPools();
    }

    private void EnsureFilesExist()
    {
        try
        {
            Directory.CreateDirectory(_soundsDir);

            if (!File.Exists(_bowReleasePath))
            {
                File.WriteAllBytes(_bowReleasePath, SynthesizeWavBytes(SoundKind.BowRelease));
            }

            if (!File.Exists(_arrowStickPath))
            {
                File.WriteAllBytes(_arrowStickPath, SynthesizeWavBytes(SoundKind.ArrowStick));
            }

            if (!File.Exists(_arrowPopPath))
            {
                File.WriteAllBytes(_arrowPopPath, SynthesizeWavBytes(SoundKind.ArrowPop));
            }

            _filesReady = true;
        }
        catch
        {
            _filesReady = false;
        }
    }

    private void PlayFromPool(ref MediaPlayer[]? pool, ref int index, string filePath)
    {
        if (!_filesReady)
        {
            EnsureFilesExist();
            if (!_filesReady)
            {
                return;
            }
        }

        try
        {
            if (pool is null)
            {
                pool = new MediaPlayer[PoolSizePerSound];
                var uri = new Uri(filePath, UriKind.Absolute);
                for (int i = 0; i < PoolSizePerSound; i++)
                {
                    var player = new MediaPlayer
                    {
                        Volume = DefaultVolume
                    };
                    player.MediaFailed += OnPlayerMediaFailed;
                    player.Open(uri);
                    pool[i] = player;
                }
            }

            var active = pool[index];
            index = (index + 1) % pool.Length;
            active.Position = TimeSpan.Zero;
            active.Play();
        }
        catch
        {
            // Ignore audio playback errors if no audio device is available.
        }
    }

    public static byte[] SynthesizeWavBytes(SoundKind kind)
    {
        short[] samples = kind switch
        {
            SoundKind.BowRelease => GenerateBowReleaseSamples(),
            SoundKind.ArrowStick => GenerateArrowStickSamples(),
            SoundKind.ArrowPop => GenerateArrowPopSamples(),
            _ => GenerateArrowStickSamples()
        };

        return EncodePcm16MonoWav(samples, SampleRate);
    }

    private static short[] GenerateBowReleaseSamples()
    {
        const double durationSec = 0.14;
        int count = (int)(SampleRate * durationSec);
        var samples = new short[count];
        var rng = new Random(1337);

        double phase1 = 0.0;
        double phase2 = 0.0;
        double lastNoise = 0.0;

        for (int i = 0; i < count; i++)
        {
            double t = (double)i / SampleRate;
            double attack = Math.Min(1.0, t / 0.004);

            // Elastic plucked string with slight downward pitch bend.
            double f1 = 190.0 + 42.0 * Math.Exp(-t * 36.0);
            double f2 = f1 * 2.0;

            phase1 += 2.0 * Math.PI * f1 / SampleRate;
            phase2 += 2.0 * Math.PI * f2 / SampleRate;

            double stringBody =
                (Math.Sin(phase1) * 0.62 + Math.Sin(phase2) * 0.25) *
                Math.Exp(-t * 22.0);

            // Subtle filtered air whoosh.
            double rawNoise = rng.NextDouble() * 2.0 - 1.0;
            lastNoise = lastNoise * 0.80 + rawNoise * 0.20;
            double whooshEnv = Math.Sin(Math.Clamp(t / 0.085, 0.0, 1.0) * Math.PI);
            double whoosh = lastNoise * whooshEnv * 0.22;

            double value = (stringBody + whoosh) * attack * 0.85;
            samples[i] = ToInt16(value);
        }

        return samples;
    }

    private static short[] GenerateArrowStickSamples()
    {
        const double durationSec = 0.095;
        int count = (int)(SampleRate * durationSec);
        var samples = new short[count];
        var rng = new Random(7331);

        double phaseLow = 0.0;
        double phaseWood = 0.0;

        for (int i = 0; i < count; i++)
        {
            double t = (double)i / SampleRate;
            double attack = Math.Min(1.0, t / 0.002);

            double fLow = 135.0 + 28.0 * Math.Exp(-t * 60.0);
            double fWood = 520.0 - 65.0 * (t / durationSec);

            phaseLow += 2.0 * Math.PI * fLow / SampleRate;
            phaseWood += 2.0 * Math.PI * fWood / SampleRate;

            double thump = Math.Sin(phaseLow) * Math.Exp(-t * 48.0) * 0.72;
            double tap = Math.Sin(phaseWood) * Math.Exp(-t * 95.0) * 0.34;
            double transient = (rng.NextDouble() * 2.0 - 1.0) * Math.Exp(-t * 220.0) * 0.24;

            double value = (thump + tap + transient) * attack * 0.88;
            samples[i] = ToInt16(value);
        }

        return samples;
    }

    private static short[] GenerateArrowPopSamples()
    {
        const double durationSec = 0.085;
        int count = (int)(SampleRate * durationSec);
        var samples = new short[count];
        var rng = new Random(4242);

        double phasePop = 0.0;
        double phaseHarmonic = 0.0;

        for (int i = 0; i < count; i++)
        {
            double t = (double)i / SampleRate;
            double attack = Math.Min(1.0, t / 0.003);

            // Playful rising woody pop chirp.
            double fPop = 215.0 + 330.0 * (1.0 - Math.Exp(-t * 48.0));
            double fHarm = 640.0 + 90.0 * (1.0 - Math.Exp(-t * 35.0));

            phasePop += 2.0 * Math.PI * fPop / SampleRate;
            phaseHarmonic += 2.0 * Math.PI * fHarm / SampleRate;

            double popBody = Math.Sin(phasePop) * Math.Exp(-t * 44.0) * 0.72;
            double woodHarm = Math.Sin(phaseHarmonic) * Math.Exp(-t * 78.0) * 0.28;
            double click = (rng.NextDouble() * 2.0 - 1.0) * Math.Exp(-t * 260.0) * 0.16;

            double value = (popBody + woodHarm + click) * attack * 0.86;
            samples[i] = ToInt16(value);
        }

        return samples;
    }

    private static short ToInt16(double normalized)
    {
        double clamped = Math.Clamp(normalized, -1.0, 1.0);
        return (short)Math.Round(clamped * short.MaxValue);
    }

    private static byte[] EncodePcm16MonoWav(short[] samples, int sampleRate)
    {
        int dataSize = samples.Length * sizeof(short);
        int fileSizeMinus8 = 36 + dataSize;

        using var ms = new MemoryStream(44 + dataSize);
        using var writer = new BinaryWriter(ms);

        // RIFF header
        writer.Write("RIFF"u8);
        writer.Write(fileSizeMinus8);
        writer.Write("WAVE"u8);

        // fmt chunk
        writer.Write("fmt "u8);
        writer.Write(16); // PCM chunk size
        writer.Write((short)1); // PCM format
        writer.Write((short)1); // Mono
        writer.Write(sampleRate);
        writer.Write(sampleRate * sizeof(short)); // Byte rate
        writer.Write((short)sizeof(short)); // Block align
        writer.Write((short)16); // Bits per sample

        // data chunk
        writer.Write("data"u8);
        writer.Write(dataSize);
        for (int i = 0; i < samples.Length; i++)
        {
            writer.Write(samples[i]);
        }

        return ms.ToArray();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        ResetPools();
        _disposed = true;
    }

    private void ClosePool(MediaPlayer[]? pool)
    {
        if (pool is null)
        {
            return;
        }

        foreach (var player in pool)
        {
            try
            {
                player.MediaFailed -= OnPlayerMediaFailed;
                player.Stop();
                player.Close();
            }
            catch
            {
                // Ignore cleanup errors.
            }
        }
    }
}
