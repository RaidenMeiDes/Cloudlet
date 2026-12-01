using NAudio.Dsp;
using NAudio.Wave;

namespace AuraIsland.Host.Services;

public sealed class AudioSpectrumService : IDisposable
{
    private const int FftLength = 1024;
    private const int Log2FftLength = 10;
    private const int BandCount = 20;

    private WasapiLoopbackCapture? _capture;
    private readonly Complex[] _fftBuffer = new Complex[FftLength];
    private readonly float[] _ringBuffer = new float[FftLength];
    private readonly double[] _smoothedBands = new double[BandCount];
    private readonly double[] _hannWindow = new double[FftLength];
    private readonly object _lock = new();
    private int _ringPos;
    private DateTime _lastEmit = DateTime.MinValue;
    private DateTime _lastSoundUtc = DateTime.UtcNow;
    private bool _wasActive;
    private bool _enabled = true;
    private bool _mediaPlaying;
    private bool _disposed;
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

    private void TryStartCapture()
    {
        lock (_lock)
        {
            if (_capture != null || _disposed) return;
            try
            {
                _capture = new WasapiLoopbackCapture();
                _capture.DataAvailable += OnDataAvailable;
                _capture.RecordingStopped += OnRecordingStopped;
                _capture.StartRecording();
            }
            catch
            {
                StopCapture();
            }
        }
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (!_enabled || _disposed || e.BytesRecorded <= 0 || _capture == null) return;

        int channels = Math.Max(1, _capture.WaveFormat.Channels);
        int bytesPerSample = Math.Max(4, _capture.WaveFormat.BitsPerSample / 8);
        int frameBytes = channels * bytesPerSample;
        int sampleCount = e.BytesRecorded / frameBytes;

        for (int i = 0; i < sampleCount; i++)
        {
            int offset = i * frameBytes;
            float mono = 0f;
            if (_capture.WaveFormat.Encoding == WaveFormatEncoding.IeeeFloat && bytesPerSample == 4)
            {
                for (int c = 0; c < channels; c++)
                {
                    mono += BitConverter.ToSingle(e.Buffer, offset + c * 4);
                }
                mono /= channels;
            }
            _ringBuffer[_ringPos] = mono;
            _ringPos = (_ringPos + 1) % FftLength;
        }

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
        // Auto-recover if default audio output device changed
        if (_enabled && !_disposed)
        {
            StopCapture();
            _ = Task.Delay(1500).ContinueWith(_ =>
            {
                if (_enabled && !_disposed) TryStartCapture();
            });
        }
    }

    private void StopCapture()
    {
        lock (_lock)
        {
            if (_capture != null)
            {
                try
                {
                    _capture.DataAvailable -= OnDataAvailable;
                    _capture.RecordingStopped -= OnRecordingStopped;
                    _capture.StopRecording();
                    _capture.Dispose();
                }
                catch { }
                _capture = null;
            }
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _idleSleepTimer.Dispose();
        StopCapture();
    }
}
