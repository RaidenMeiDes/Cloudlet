using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using AuraIsland.Host.Models;
using AuraIsland.Host.Native;
using LibreHardwareMonitor.Hardware;

namespace AuraIsland.Host.Services;

public sealed class HardwareService : IDisposable
{
    private static readonly bool IsProcessElevated = ConfigService.IsElevated();

    private readonly object _sensorLock = new();
    private readonly System.Threading.Timer _timer;
    private readonly NvmlInterop _nvml;
    private Computer? _lhmComputer;
    private volatile bool _enabled = true;
    private bool _started;
    private bool _expandedOnMonitor;
    private bool _needsIdleMetric = true;
    private bool _adminSensorsEnabled;
    private volatile bool _disposed;
    private int _sampling;
    private int _currentIntervalMs = 1500;

    private ulong _prevIdleTime;
    private ulong _prevKernelTime;
    private ulong _prevUserTime;
    private bool _hasPrevCpuTimes;
    private long _prevRxBytes = -1;
    private long _prevTxBytes = -1;
    private DateTime _prevNetTime = DateTime.UtcNow;
    private string _fallbackGpuName = string.Empty;

    public HardwareStatsDto Current { get; private set; } = new();
    public event Action<HardwareStatsDto>? StatsUpdated;

    public HardwareService()
    {
        _nvml = new NvmlInterop();
        TryInitSafeCounters();
        _timer = new System.Threading.Timer(_ => Sample(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public void Configure(bool enabled, bool enableAdminSensors)
    {
        lock (_sensorLock)
        {
            if (_disposed) return;

            _enabled = enabled;
            bool wantAdmin = enabled && enableAdminSensors && IsProcessElevated;
            if (wantAdmin != _adminSensorsEnabled)
            {
                _adminSensorsEnabled = wantAdmin;
                if (wantAdmin)
                {
                    TryInitLibreHardwareMonitorLocked();
                }
                else
                {
                    DisposeLibreHardwareMonitorLocked();
                }
            }

            if (_started)
            {
                ApplyTimerCadenceLocked();
            }
        }
    }

    public void Start()
    {
        lock (_sensorLock)
        {
            if (_disposed) return;
            _started = true;
            ApplyTimerCadenceLocked(initialDelayMs: 300);
        }
    }

    public void SetSamplingCadence(bool expandedOnMonitor, bool needsIdleMetric)
    {
        lock (_sensorLock)
        {
            if (_disposed) return;
            _expandedOnMonitor = expandedOnMonitor;
            _needsIdleMetric = needsIdleMetric;
            if (_started)
            {
                ApplyTimerCadenceLocked(initialDelayMs: 200);
            }
        }
    }

    private void ApplyTimerCadenceLocked(int initialDelayMs = 200)
    {
        int nextInterval = !_enabled
            ? Timeout.Infinite
            : _expandedOnMonitor
                ? 1000
                : _needsIdleMetric
                    ? 2000
                    : Timeout.Infinite;

        if (nextInterval == _currentIntervalMs && _started && initialDelayMs != 300) return;
        _currentIntervalMs = nextInterval;
        if (nextInterval == Timeout.Infinite)
        {
            _timer.Change(Timeout.Infinite, Timeout.Infinite);
        }
        else
        {
            _timer.Change(initialDelayMs, nextInterval);
        }
    }

    private void TryInitSafeCounters()
    {
        if (Win32Interop.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            _prevIdleTime = idle.ToUInt64();
            _prevKernelTime = kernel.ToUInt64();
            _prevUserTime = user.ToUInt64();
            _hasPrevCpuTimes = true;
        }

        if (!_nvml.IsAvailable)
        {
            try
            {
                using var searcher = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController");
                using var results = searcher.Get();
                foreach (ManagementBaseObject obj in results)
                {
                    using (obj)
                    {
                        var name = obj["Name"]?.ToString();
                        if (!string.IsNullOrWhiteSpace(name))
                        {
                            _fallbackGpuName = name;
                            break;
                        }
                    }
                }
            }
            catch { }
        }
    }

    private void TryInitLibreHardwareMonitorLocked()
    {
        try
        {
            DisposeLibreHardwareMonitorLocked();
            _lhmComputer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMotherboardEnabled = false,
                IsMemoryEnabled = false,
                IsNetworkEnabled = false,
                IsStorageEnabled = false
            };
            _lhmComputer.Open();
        }
        catch
        {
            DisposeLibreHardwareMonitorLocked();
        }
    }

    private void DisposeLibreHardwareMonitorLocked()
    {
        if (_lhmComputer != null)
        {
            try { _lhmComputer.Close(); } catch { }
            _lhmComputer = null;
        }
    }

    private void Sample()
    {
        if (_disposed || !_enabled) return;
        if (Interlocked.Exchange(ref _sampling, 1) != 0) return;

        try
        {
            double cpuUsage = SampleCpuUsage();

            double ramUsedGb = 0;
            double ramTotalGb = 0;
            double ramUsage = 0;
            var mem = new Win32Interop.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<Win32Interop.MEMORYSTATUSEX>() };
            if (Win32Interop.GlobalMemoryStatusEx(ref mem))
            {
                ramTotalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                double availGb = mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                ramUsedGb = Math.Max(0, ramTotalGb - availGb);
                ramUsage = mem.dwMemoryLoad;
            }

            var (netDown, netUp) = SampleNetworkBps();

            double? cpuTemp = null;
            double? gpuUsage = null;
            double? gpuTemp = null;
            string gpuName;
            bool isAdminSensorActive;

            lock (_sensorLock)
            {
                if (_disposed || !_enabled) return;

                gpuName = _nvml.IsAvailable ? _nvml.GpuName : _fallbackGpuName;
                if (_nvml.IsAvailable)
                {
                    (gpuUsage, gpuTemp) = _nvml.ReadMetrics();
                }

                isAdminSensorActive = _lhmComputer != null;
                if (_lhmComputer != null)
                {
                    try
                    {
                        foreach (var hw in _lhmComputer.Hardware)
                        {
                            hw.Update();
                            if (hw.HardwareType == HardwareType.Cpu)
                            {
                                var pkgTemp = hw.Sensors.FirstOrDefault(s =>
                                    s.SensorType == SensorType.Temperature &&
                                    (s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase) ||
                                     s.Name.Contains("Tctl", StringComparison.OrdinalIgnoreCase) ||
                                     s.Name.Contains("Average", StringComparison.OrdinalIgnoreCase)))
                                    ?? hw.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature && s.Value.HasValue);
                                if (pkgTemp?.Value != null) cpuTemp = pkgTemp.Value.Value;
                            }
                            else if (hw.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
                            {
                                if (string.IsNullOrWhiteSpace(gpuName)) gpuName = hw.Name;
                                if (!gpuTemp.HasValue)
                                {
                                    var gt = hw.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature && s.Value.HasValue);
                                    if (gt?.Value != null) gpuTemp = gt.Value.Value;
                                }
                                if (!gpuUsage.HasValue)
                                {
                                    var gl = hw.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Load && s.Name.Contains("Core", StringComparison.OrdinalIgnoreCase) && s.Value.HasValue);
                                    if (gl?.Value != null) gpuUsage = gl.Value.Value;
                                }
                            }
                        }
                    }
                    catch { }
                }
            }

            Current = new HardwareStatsDto
            {
                CpuUsage = Math.Round(cpuUsage, 1),
                CpuTemp = cpuTemp.HasValue ? Math.Round(cpuTemp.Value, 1) : null,
                RamUsedGb = Math.Round(ramUsedGb, 1),
                RamTotalGb = Math.Round(ramTotalGb, 1),
                RamUsage = Math.Round(ramUsage, 1),
                GpuName = gpuName,
                GpuUsage = gpuUsage.HasValue ? Math.Round(gpuUsage.Value, 1) : null,
                GpuTemp = gpuTemp.HasValue ? Math.Round(gpuTemp.Value, 1) : null,
                NetDownBps = Math.Max(0, netDown),
                NetUpBps = Math.Max(0, netUp),
                IsAdminSensorActive = isAdminSensorActive,
                IsElevated = IsProcessElevated
            };

            StatsUpdated?.Invoke(Current);
        }
        catch { }
        finally
        {
            Interlocked.Exchange(ref _sampling, 0);
        }
    }

    private (double downBps, double upBps) SampleNetworkBps()
    {
        try
        {
            long rx = 0;
            long tx = 0;
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var stats = nic.GetIPStatistics();
                rx += stats.BytesReceived;
                tx += stats.BytesSent;
            }

            var now = DateTime.UtcNow;
            if (_prevRxBytes < 0)
            {
                _prevRxBytes = rx;
                _prevTxBytes = tx;
                _prevNetTime = now;
                return (0, 0);
            }

            double dt = Math.Max(0.2, (now - _prevNetTime).TotalSeconds);
            double down = Math.Max(0, (rx - _prevRxBytes) / dt);
            double up = Math.Max(0, (tx - _prevTxBytes) / dt);
            _prevRxBytes = rx;
            _prevTxBytes = tx;
            _prevNetTime = now;
            return (down, up);
        }
        catch
        {
            return (0, 0);
        }
    }

    private double SampleCpuUsage()
    {
        if (!Win32Interop.GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
            return 0;

        ulong idle = idleFt.ToUInt64();
        ulong kernel = kernelFt.ToUInt64();
        ulong user = userFt.ToUInt64();

        if (!_hasPrevCpuTimes)
        {
            _prevIdleTime = idle;
            _prevKernelTime = kernel;
            _prevUserTime = user;
            _hasPrevCpuTimes = true;
            return 0;
        }

        ulong idleDelta = idle >= _prevIdleTime ? idle - _prevIdleTime : 0;
        ulong kernelDelta = kernel >= _prevKernelTime ? kernel - _prevKernelTime : 0;
        ulong userDelta = user >= _prevUserTime ? user - _prevUserTime : 0;
        ulong totalDelta = kernelDelta + userDelta;

        _prevIdleTime = idle;
        _prevKernelTime = kernel;
        _prevUserTime = user;

        if (totalDelta == 0) return 0;
        double busy = totalDelta > idleDelta ? (double)(totalDelta - idleDelta) / totalDelta * 100.0 : 0.0;
        return Math.Clamp(busy, 0.0, 100.0);
    }

    public void Dispose()
    {
        lock (_sensorLock)
        {
            if (_disposed) return;
            _disposed = true;
            _nvml.Dispose();
            DisposeLibreHardwareMonitorLocked();
        }
        _timer.Dispose();
    }
}
