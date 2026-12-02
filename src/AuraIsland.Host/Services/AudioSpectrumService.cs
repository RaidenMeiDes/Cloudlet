using NAudio.Dsp;
using NAudio.Wave;

namespace AuraIsland.Host.Services;

public sealed class AudioSpectrumService : IDisposable
{
    internal enum SampleFormat
    {
        Unknown = 0,
        IeeeFloat32 = 1,
        Pcm16 = 2
    }

    private const int FftLength = 1024;
    private const int Log2FftLength = 10;
    private const int BandCount = 20;

    private static readonly Guid MediaSubtypeIeeeFloat = new("00000003-0000-0010-8000-00aa00389b71");
    private static readonly Guid MediaSubtypePcm = new("00000001-0000-0010-8000-00aa00389b71");

    private WasapiLoopbackCapture? _capture;
    private volatile int _captureChannels = 2;
    private volatile SampleFormat _captureSampleFormat = SampleFormat.IeeeFloat32;
    private volatile bool _capturing;
    private readonly Complex[] _fftBuffer = new Complex[FftLength];
    private readonly float[] _ringBuffer = new float[FftLength];
    private readonly double[] _smoothedBands = new double[BandCount];
    private readonly double[] _hannWindow = new double[FftLength];
    private readonly object _lock = new();
    private readonly CancellationTokenSource _disposeCts = new();
    private int _ringPos;
    private DateTime _lastEmit = DateTime.MinValue;
    private DateTime _lastSoundUtc = DateTime.UtcNow;
    private bool _wasActive;
    private volatile bool _enabled = true;
    private volatile bool _mediaPlaying;
    private volatile bool _disposed;
    private readonly System.Threading.Timer _idleSleepTimer;

    public event Action<double[]>? SpectrumUpdated;

    public AudioSpectrumService()
    {
        for (int i = 0; i < FftLength; i++)
        {
            _hannWindow[i] = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (FftLength - 1)));
        }
        _idleSleepTimer = new System.Threading.Timer(_ => CheckSilenceSleep(), null, 5000, 4000);
    }

    public void Start()
    {
        if (!_enabled || _disposed) return;
        _lastSoundUtc = DateTime.UtcNow;
        TryStartCapture();
    }

    public void NotifyAudioExpected(bool isPlaying)
    {
        _mediaPlaying = isPlaying;
        if (isPlaying && _enabled && !_disposed)
        {
            _lastSoundUtc = DateTime.UtcNow;
            TryStartCapture();
        }
    }

    private void CheckSilenceSleep()
    {
        if (_disposed || !_enabled || _mediaPlaying) return;
        if (_capture != null && (DateTime.UtcNow - _lastSoundUtc).TotalSeconds >= 10)
        {
            StopCapture();
        }
    }

    public void SetEnabled(bool enabled)
    {
        _enabled = enabled;
        if (!enabled)
        {
            StopCapture();
            SpectrumUpdated?.Invoke(new double[BandCount]);
        }
        else
        {
            TryStartCapture();
        }
    }

    internal static SampleFormat ResolveSampleFormat(WaveFormat format)
    {
        if (format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32)
            return SampleFormat.IeeeFloat32;
        if (format.Encoding == WaveFormatEncoding.Pcm && format.BitsPerSample == 16)
            return SampleFormat.Pcm16;

        if (format.Encoding == WaveFormatEncoding.Extensible)
        {
            if (format is WaveFormatExtensible ext)
            {
                if (ext.SubFormat == MediaSubtypeIeeeFloat && format.BitsPerSample == 32)
                    return SampleFormat.IeeeFloat32;
                if (ext.SubFormat == MediaSubtypePcm && format.BitsPerSample == 16)
                    return SampleFormat.Pcm16;
            }
            if (format.BitsPerSample == 32) return SampleFormat.IeeeFloat32;
            if (format.BitsPerSample == 16) return SampleFormat.Pcm16;
        }

        return SampleFormat.Unknown;
    }

    internal static int DecodeInterleavedToMono(
        byte[] buffer,
        int bytesRecorded,
        int channels,
        SampleFormat format,
        float[] ringBuffer,
        ref int ringPos)
    {
        if (bytesRecorded <= 0 || channels <= 0 || format == SampleFormat.Unknown || ringBuffer.Length == 0)
            return 0;

        int bytesPerSample = format == SampleFormat.Pcm16 ? 2 : 4;
        int frameBytes = channels * bytesPerSample;
        int available = Math.Min(bytesRecorded, buffer.Length);
        int sampleCount = available / frameBytes;
        int ringLen = ringBuffer.Length;

        if (format == SampleFormat.IeeeFloat32)
        {
            for (int i = 0; i < sampleCount; i++)
            {
                int offset = i * frameBytes;
                float mono = 0f;
                for (int c = 0; c < channels; c++)
                {
                    mono += BitConverter.ToSingle(buffer, offset + c * 4);
                }
                ringBuffer[ringPos] = mono / channels;
                ringPos = (ringPos + 1) % ringLen;
            }
        }
        else if (format == SampleFormat.Pcm16)
        {
            for (int i = 0; i < sampleCount; i++)
            {
                int offset = i * frameBytes;
                float mono = 0f;
                for (int c = 0; c < channels; c++)
                {
                    mono += BitConverter.ToInt16(buffer, offset + c * 2) / 32768f;
                }
                ringBuffer[ringPos] = mono / channels;
                ringPos = (ringPos + 1) % ringLen;
            }
        }

        return sampleCount;
    }

    private void TryStartCapture()
    {
        lock (_lock)
        {
            if (_capture != null || _disposed) return;
            try
            {
                var cap = new WasapiLoopbackCapture();
                _captureChannels = Math.Max(1, cap.WaveFormat.Channels);
                _captureSampleFormat = ResolveSampleFormat(cap.WaveFormat);
                cap.DataAvailable += OnDataAvailable;
                cap.RecordingStopped += OnRecordingStopped;
                _capture = cap;
                _capturing = true;
                cap.StartRecording();
            }
            catch
            {
                StopCapture();
            }
        }
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (!_enabled || _disposed || !_capturing || e.BytesRecorded <= 0) return;

        int channels = _captureChannels;
        var format = _captureSampleFormat;
        if (format == SampleFormat.Unknown) return;

        int decoded = DecodeInterleavedToMono(e.Buffer, e.BytesRecorded, channels, format, _ringBuffer, ref _ringPos);
        if (decoded <= 0) return;

        var now = DateTime.UtcNow;
        if ((now - _lastEmit).TotalMilliseconds < 33) return; // ~30fps cap
        _lastEmit = now;

        ComputeAndEmitBands();
    }

    private void ComputeAndEmitBands()
    {
        double energy = 0;
        for (int i = 0; i < FftLength; i++)
        {
            float sample = _ringBuffer[(_ringPos + i) % FftLength];
            energy += sample * sample;
            _fftBuffer[i].X = (float)(sample * _hannWindow[i]);
            _fftBuffer[i].Y = 0;
        }

        double rms = Math.Sqrt(energy / FftLength);
        if (rms < 0.0008)
        {
            if (!_wasActive) return;
            bool anyLeft = false;
            for (int b = 0; b < BandCount; b++)
            {
                _smoothedBands[b] *= 0.65;
                if (_smoothedBands[b] < 0.015) _smoothedBands[b] = 0;
                else anyLeft = true;
            }
            SpectrumUpdated?.Invoke((double[])_smoothedBands.Clone());
            if (!anyLeft) _wasActive = false;
            return;
        }

        _wasActive = true;
        _lastSoundUtc = DateTime.UtcNow;
        FastFourierTransform.FFT(true, Log2FftLength, _fftBuffer);

        int usableBins = FftLength / 2;
        double minBin = 1.0;
        double maxBin = usableBins * 0.45; // focus on musical 40Hz - 10kHz range

        for (int b = 0; b < BandCount; b++)
        {
            double t0 = (double)b / BandCount;
            double t1 = (double)(b + 1) / BandCount;
            int start = Math.Clamp((int)(minBin * Math.Pow(maxBin / minBin, t0)), 1, usableBins - 1);
            int end = Math.Clamp((int)(minBin * Math.Pow(maxBin / minBin, t1)), start + 1, usableBins);

            double sum = 0;
            for (int bin = start; bin < end; bin++)
            {
                double mag = Math.Sqrt(_fftBuffer[bin].X * _fftBuffer[bin].X + _fftBuffer[bin].Y * _fftBuffer[bin].Y);
                sum += mag;
            }
            double avg = sum / (end - start);

            // Perceptual log scaling with subtle treble boost
            double trebleBoost = 1.0 + b * 0.08;
            double db = 20.0 * Math.Log10(avg * trebleBoost * 18.0 + 1e-6);
            double normalized = Math.Clamp((db + 38.0) / 38.0, 0.0, 1.0);
            normalized = Math.Pow(normalized, 1.15);

            // Fast attack, smooth decay
            _smoothedBands[b] = normalized > _smoothedBands[b]
                ? _smoothedBands[b] * 0.35 + normalized * 0.65
                : _smoothedBands[b] * 0.72 + normalized * 0.28;
        }

        SpectrumUpdated?.Invoke((double[])_smoothedBands.Clone());
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        // Auto-recover off the NAudio capture thread to avoid self-deadlock
        if (!_enabled || _disposed) return;

        CancellationToken token;
        try { token = _disposeCts.Token; }
        catch (ObjectDisposedException) { return; }

        _ = Task.Run(async () =>
        {
            try
            {
                StopCapture();
                await Task.Delay(1500, token);
                if (_enabled && !_disposed && !token.IsCancellationRequested)
                {
                    TryStartCapture();
                }
            }
            catch (OperationCanceledException) { }
            catch { }
        }, token);
    }

    private void StopCapture()
    {
        WasapiLoopbackCapture? toStop;
        lock (_lock)
        {
            _capturing = false;
            toStop = _capture;
            _capture = null;
        }

        if (toStop != null)
        {
            try
            {
                toStop.DataAvailable -= OnDataAvailable;
                toStop.RecordingStopped -= OnRecordingStopped;
                toStop.StopRecording();
                toStop.Dispose();
            }
            catch { }
        }
    }

    public void Dispose()
    {
        _disposed = true;
        try { _disposeCts.Cancel(); } catch { }
        _idleSleepTimer.Dispose();
        StopCapture();
        try { _disposeCts.Dispose(); } catch { }
    }
}
