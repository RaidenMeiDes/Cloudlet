using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace AuraIsland.Host.Native;

/// <summary>
/// User-mode NVIDIA NVML reader. Requires zero admin privileges and zero kernel drivers.
/// Uses nvml.dll shipped alongside standard NVIDIA display drivers.
/// </summary>
public sealed class NvmlInterop : IDisposable
{
    private const int NVML_SUCCESS = 0;
    private const uint NVML_TEMPERATURE_GPU = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlUtilization
    {
        public uint Gpu;
        public uint Memory;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlInitV2Delegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlShutdownDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlDeviceGetHandleByIndexV2Delegate(uint index, out IntPtr device);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlDeviceGetNameDelegate(IntPtr device, StringBuilder name, uint length);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlDeviceGetTemperatureDelegate(IntPtr device, uint sensorType, out uint temp);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlDeviceGetUtilizationRatesDelegate(IntPtr device, out NvmlUtilization utilization);

    private readonly object _lock = new();
    private IntPtr _libHandle;
    private IntPtr _deviceHandle;
    private NvmlShutdownDelegate? _shutdown;
    private NvmlDeviceGetTemperatureDelegate? _getTemperature;
    private NvmlDeviceGetUtilizationRatesDelegate? _getUtilization;
    private bool _disposed;

    public bool IsAvailable { get; private set; }
    public string GpuName { get; private set; } = string.Empty;

    public NvmlInterop()
    {
        TryInitialize();
    }

    private void TryInitialize()
    {
        try
        {
            string[] candidates =
            [
                "nvml.dll",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvml.dll"),
                Path.Combine(Environment.SystemDirectory, "nvml.dll")
            ];

            foreach (var candidate in candidates)
            {
                if (NativeLibrary.TryLoad(candidate, out _libHandle))
                    break;
            }

            if (_libHandle == IntPtr.Zero) return;

            var init = GetProc<NvmlInitV2Delegate>("nvmlInit_v2");
            _shutdown = GetProc<NvmlShutdownDelegate>("nvmlShutdown");
            var getHandle = GetProc<NvmlDeviceGetHandleByIndexV2Delegate>("nvmlDeviceGetHandleByIndex_v2");
            var getName = GetProc<NvmlDeviceGetNameDelegate>("nvmlDeviceGetName");
            _getTemperature = GetProc<NvmlDeviceGetTemperatureDelegate>("nvmlDeviceGetTemperature");
            _getUtilization = GetProc<NvmlDeviceGetUtilizationRatesDelegate>("nvmlDeviceGetUtilizationRates");

            if (init == null || getHandle == null || _getTemperature == null || _getUtilization == null)
            {
                Cleanup();
                return;
            }

            if (init() != NVML_SUCCESS)
            {
                Cleanup();
                return;
            }

            if (getHandle(0, out _deviceHandle) != NVML_SUCCESS || _deviceHandle == IntPtr.Zero)
            {
                _shutdown?.Invoke();
                Cleanup();
                return;
            }

            if (getName != null)
            {
                var sb = new StringBuilder(96);
                if (getName(_deviceHandle, sb, (uint)sb.Capacity) == NVML_SUCCESS)
                {
                    GpuName = sb.ToString();
                }
            }

            IsAvailable = true;
        }
        catch
        {
            Cleanup();
        }
    }

    public (double? usage, double? temp) ReadMetrics()
    {
        lock (_lock)
        {
            if (_disposed || !IsAvailable || _deviceHandle == IntPtr.Zero || _libHandle == IntPtr.Zero)
                return (null, null);

            double? usage = null;
            double? temp = null;

            try
            {
                if (_getUtilization != null && _getUtilization(_deviceHandle, out var util) == NVML_SUCCESS)
                {
                    usage = util.Gpu;
                }

                if (_getTemperature != null && _getTemperature(_deviceHandle, NVML_TEMPERATURE_GPU, out uint t) == NVML_SUCCESS)
                {
                    temp = t;
                }
            }
            catch { }

            return (usage, temp);
        }
    }

    private T? GetProc<T>(string name) where T : Delegate
    {
        if (NativeLibrary.TryGetExport(_libHandle, name, out var ptr))
        {
            return Marshal.GetDelegateForFunctionPointer<T>(ptr);
        }
        return null;
    }

    private void Cleanup()
    {
        IsAvailable = false;
        _deviceHandle = IntPtr.Zero;
        _shutdown = null;
        _getTemperature = null;
        _getUtilization = null;
        if (_libHandle != IntPtr.Zero)
        {
            try { NativeLibrary.Free(_libHandle); } catch { }
            _libHandle = IntPtr.Zero;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            if (IsAvailable)
            {
                try { _shutdown?.Invoke(); } catch { }
            }
            Cleanup();
        }
    }
}
