using System.Management;
using System.Windows.Threading;
using AuraIsland.Host.Models;
using AuraIsland.Host.Native;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using Windows.Devices.Enumeration;

namespace AuraIsland.Host.Services;

public sealed class SystemHudService : IMMNotificationClient, IDisposable
{
    private readonly object _audioLock = new();
    private readonly object _btLock = new();
    private MMDeviceEnumerator? _deviceEnumerator;
    private MMDevice? _audioDevice;
    private ManagementEventWatcher? _brightnessWatcher;
    private readonly System.Threading.Timer _pollTimer;
    private readonly System.Threading.Timer _bluetoothTimer;

    private volatile bool _enabled = true;
    private volatile bool _disposed;
    private int _pollingKeys;
    private int _pollingBt;
    private bool _volumeInitialized;
    private float _lastVolume = -1;
    private bool _lastMuted;
    private bool _lastCaps;
    private bool _lastNum;
    private IntPtr _lastImeHwnd;
    private string _lastImeLabel = string.Empty;
    private byte _lastAcStatus = 255;
    private bool _lowBatteryAlerted;
    private readonly HashSet<string> _connectedBtIds = new();
    private bool _btInitialized;

    public event Action<HudEventDto>? HudTriggered;

    public SystemHudService()
    {
        _lastCaps = (Win32Interop.GetKeyState(Win32Interop.VK_CAPITAL) & 1) != 0;
        _lastNum = (Win32Interop.GetKeyState(Win32Interop.VK_NUMLOCK) & 1) != 0;
        if (Win32Interop.GetSystemPowerStatus(out var ps))
        {
            _lastAcStatus = ps.ACLineStatus;
        }

        _pollTimer = new System.Threading.Timer(_ => PollKeyAndImeState(), null, Timeout.Infinite, Timeout.Infinite);
        _bluetoothTimer = new System.Threading.Timer(_ => _ = PollBluetoothAsync(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public void SetEnabled(bool enabled)
    {
        _enabled = enabled;
    }

    public void Start()
    {
        InitAudioVolumeWatcher();
        InitBrightnessWatcher();
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        _pollTimer.Change(400, 180);
        _bluetoothTimer.Change(1500, 5000);
    }

    public void AdjustVolume(float delta)
    {
        lock (_audioLock)
        {
            if (_disposed) return;
            try
            {
                EnsureAudioDeviceLocked();
                if (_audioDevice?.AudioEndpointVolume == null) return;
                float current = _audioDevice.AudioEndpointVolume.MasterVolumeLevelScalar;
                float next = Math.Clamp(current + delta, 0f, 1f);
                if (_audioDevice.AudioEndpointVolume.Mute && delta > 0)
                {
                    _audioDevice.AudioEndpointVolume.Mute = false;
                }
                _audioDevice.AudioEndpointVolume.MasterVolumeLevelScalar = next;
            }
            catch { }
        }
    }

    public void ToggleMute()
    {
        lock (_audioLock)
        {
            if (_disposed) return;
            try
            {
                EnsureAudioDeviceLocked();
                if (_audioDevice?.AudioEndpointVolume == null) return;
                _audioDevice.AudioEndpointVolume.Mute = !_audioDevice.AudioEndpointVolume.Mute;
            }
            catch { }
        }
    }

    private void InitAudioVolumeWatcher()
    {
        lock (_audioLock)
        {
            if (_disposed) return;
            try
            {
                _deviceEnumerator = new MMDeviceEnumerator();
                _deviceEnumerator.RegisterEndpointNotificationCallback(this);
                EnsureAudioDeviceLocked(forceRebind: true);
                _volumeInitialized = true;
            }
            catch { }
        }
    }

    private void EnsureAudioDevice(bool forceRebind = false)
    {
        lock (_audioLock)
        {
            EnsureAudioDeviceLocked(forceRebind);
        }
    }

    private void EnsureAudioDeviceLocked(bool forceRebind = false)
    {
        if (_disposed || _deviceEnumerator == null) return;
        if (!forceRebind && _audioDevice != null) return;

        MMDevice? newDevice = null;
        try
        {
            if (_audioDevice != null)
            {
                try { _audioDevice.AudioEndpointVolume.OnVolumeNotification -= OnVolumeNotification; } catch { }
                try { _audioDevice.Dispose(); } catch { }
                _audioDevice = null;
            }

            newDevice = _deviceEnumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            _lastVolume = newDevice.AudioEndpointVolume.MasterVolumeLevelScalar;
            _lastMuted = newDevice.AudioEndpointVolume.Mute;
            newDevice.AudioEndpointVolume.OnVolumeNotification += OnVolumeNotification;
            _audioDevice = newDevice;
            newDevice = null;
        }
        catch
        {
            if (newDevice != null)
            {
                try { newDevice.Dispose(); } catch { }
            }
            _audioDevice = null;
        }
    }

    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (flow == DataFlow.Render && role == Role.Multimedia && !_disposed)
        {
            // Never call Core Audio synchronously inside IMMNotificationClient callback
            _ = Task.Run(() => EnsureAudioDevice(forceRebind: true));
        }
    }

    public void OnDeviceStateChanged(string deviceId, DeviceState newState) { }
    public void OnDeviceAdded(string pwstrDeviceId) { }
    public void OnDeviceRemoved(string deviceId) { }
    public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }

    private void OnVolumeNotification(AudioVolumeNotificationData data)
    {
        if (!_enabled || !_volumeInitialized || _disposed) return;

        int pct = (int)Math.Round(data.MasterVolume * 100);
        int prevPct = (int)Math.Round(_lastVolume * 100);
        if (pct == prevPct && data.Muted == _lastMuted) return;

        _lastVolume = data.MasterVolume;
        _lastMuted = data.Muted;

        Emit(new HudEventDto
        {
            Kind = "volume",
            Title = data.Muted ? "已静音" : "系统音量",
            Value = pct,
            Muted = data.Muted,
            Accent = data.Muted ? "#f87171" : "#60a5fa",
            DurationMs = 1900
        });
    }

    private void InitBrightnessWatcher()
    {
        try
        {
            var scope = new ManagementScope(@"\\.\root\WMI");
            var query = new WqlEventQuery("SELECT * FROM WmiMonitorBrightnessEvent");
            _brightnessWatcher = new ManagementEventWatcher(scope, query);
            _brightnessWatcher.EventArrived += (_, args) =>
            {
                if (!_enabled || _disposed) return;
                try
                {
                    var level = Convert.ToInt32(args.NewEvent.Properties["Brightness"].Value);
                    Emit(new HudEventDto
                    {
                        Kind = "brightness",
                        Title = "屏幕亮度",
                        Value = Math.Clamp(level, 0, 100),
                        Accent = "#fbbf24",
                        DurationMs = 1900
                    });
                }
                catch { }
            };
            _brightnessWatcher.Start();
        }
        catch
        {
            // Desktop monitors without WMI brightness simply skip gracefully
        }
    }

    private static (bool caps, bool num) ReadLockKeyStates()
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.HasShutdownStarted && !dispatcher.HasShutdownFinished)
        {
            try
            {
                return dispatcher.Invoke(
                    () => (
                        (Win32Interop.GetKeyState(Win32Interop.VK_CAPITAL) & 1) != 0,
                        (Win32Interop.GetKeyState(Win32Interop.VK_NUMLOCK) & 1) != 0
                    ),
                    DispatcherPriority.Background,
                    CancellationToken.None,
                    TimeSpan.FromMilliseconds(100));
            }
            catch { }
        }

        return (
            (Win32Interop.GetKeyState(Win32Interop.VK_CAPITAL) & 1) != 0,
            (Win32Interop.GetKeyState(Win32Interop.VK_NUMLOCK) & 1) != 0
        );
    }

    private void PollKeyAndImeState()
    {
        if (!_enabled || _disposed) return;
        if (Interlocked.Exchange(ref _pollingKeys, 1) != 0) return;

        try
        {
            var (caps, num) = ReadLockKeyStates();
            if (caps != _lastCaps)
            {
                _lastCaps = caps;
                Emit(new HudEventDto
                {
                    Kind = "caps",
                    Title = caps ? "大写锁定已开启" : "大写锁定已关闭",
                    Subtitle = caps ? "CAPS ON" : "CAPS OFF",
                    Accent = caps ? "#a78bfa" : "#94a3b8",
                    DurationMs = 1600
                });
            }

            if (num != _lastNum)
            {
                _lastNum = num;
                Emit(new HudEventDto
                {
                    Kind = "caps",
                    Title = num ? "数字键盘已开启" : "数字键盘已关闭",
                    Subtitle = num ? "NUM ON" : "NUM OFF",
                    Accent = num ? "#34d399" : "#94a3b8",
                    DurationMs = 1500
                });
            }

            // Detect foreground keyboard layout / Chinese-English IME switch
            IntPtr fg = Win32Interop.GetForegroundWindow();
            if (fg != IntPtr.Zero)
            {
                uint tid = Win32Interop.GetWindowThreadProcessId(fg, out _);
                IntPtr hkl = Win32Interop.GetKeyboardLayout(tid);
                int langId = (int)(hkl.ToInt64() & 0xFFFF);
                bool isChinese = langId is 0x0804 or 0x0404 or 0x0C04 or 0x1004;
                bool isCjk = isChinese || langId is 0x0411 or 0x0412;

                string label = isChinese ? "中" : langId == 0x0411 ? "日" : langId == 0x0412 ? "韩" : "EN";
                if (isCjk)
                {
                    IntPtr imeWnd = Win32Interop.ImmGetDefaultIMEWnd(fg);
                    if (imeWnd != IntPtr.Zero)
                    {
                        if (Win32Interop.SendMessageTimeout(
                                imeWnd,
                                Win32Interop.WM_IME_CONTROL,
                                (IntPtr)Win32Interop.IMC_GETCONVERSIONMODE,
                                IntPtr.Zero,
                                Win32Interop.SMTO_ABORTIFHUNG | Win32Interop.SMTO_BLOCK,
                                100,
                                out IntPtr convPtr) != IntPtr.Zero)
                        {
                            int conv = unchecked((int)convPtr.ToInt64());
                            // Bit 0 (IME_CMODE_NATIVE) indicates native CJK mode vs English alphanumeric mode
                            if ((conv & 1) == 0) label = "EN";
                        }
                    }
                }

                // Only emit IME HUD when toggled inside the SAME foreground window (prevents Alt-Tab false popups)
                if (fg == _lastImeHwnd && !string.IsNullOrEmpty(_lastImeLabel) && label != _lastImeLabel)
                {
                    string imeTitle = label switch
                    {
                        "中" => "中文输入",
                        "日" => "日文输入",
                        "韩" => "韩文输入",
                        _ => "英文输入"
                    };
                    Emit(new HudEventDto
                    {
                        Kind = "ime",
                        Title = imeTitle,
                        Subtitle = label,
                        Accent = label == "EN" ? "#94a3b8" : "#38bdf8",
                        DurationMs = 1300
                    });
                }
                _lastImeHwnd = fg;
                _lastImeLabel = label;
            }
        }
        catch { }
        finally
        {
            Interlocked.Exchange(ref _pollingKeys, 0);
        }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (!_enabled || _disposed) return;
        if (e.Mode != PowerModes.StatusChange) return;

        try
        {
            if (Win32Interop.GetSystemPowerStatus(out var ps))
            {
                bool hasBattery = ps.BatteryFlag != 128 && ps.BatteryLifePercent <= 100;
                if (ps.ACLineStatus != _lastAcStatus)
                {
                    _lastAcStatus = ps.ACLineStatus;
                    bool onAc = ps.ACLineStatus == 1;
                    Emit(new HudEventDto
                    {
                        Kind = "power",
                        Title = onAc ? "已接入电源" : "已切换电池供电",
                        Subtitle = hasBattery ? $"{ps.BatteryLifePercent}%" : null,
                        Value = hasBattery ? ps.BatteryLifePercent : null,
                        Accent = onAc ? "#34d399" : "#fbbf24",
                        DurationMs = 2400
                    });
                }

                if (hasBattery && ps.ACLineStatus == 0 && ps.BatteryLifePercent <= 20 && !_lowBatteryAlerted)
                {
                    _lowBatteryAlerted = true;
                    Emit(new HudEventDto
                    {
                        Kind = "power",
                        Title = "电量偏低",
                        Subtitle = $"剩余 {ps.BatteryLifePercent}%",
                        Value = ps.BatteryLifePercent,
                        Accent = "#f87171",
                        DurationMs = 3000
                    });
                }
                else if (ps.ACLineStatus == 1 || ps.BatteryLifePercent > 25)
                {
                    _lowBatteryAlerted = false;
                }
            }
        }
        catch { }
    }

    private async Task PollBluetoothAsync()
    {
        if (!_enabled || _disposed) return;
        if (Interlocked.Exchange(ref _pollingBt, 1) != 0) return;

        try
        {
            // Query connected Bluetooth paired devices via WinRT DeviceInformation
            const string selector = "System.Devices.Aep.ProtocolId:=\"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}\" AND System.Devices.Aep.IsConnected:=System.StructuredQueryType.Boolean#True";
            string[] props = ["System.Devices.Aep.IsConnected", "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2"];
            var devices = await DeviceInformation.FindAllAsync(selector, props, DeviceInformationKind.AssociationEndpoint);

            var eventsToEmit = new List<HudEventDto>();
            var currentSet = new HashSet<string>();

            lock (_btLock)
            {
                foreach (var d in devices)
                {
                    currentSet.Add(d.Id);
                    if (_btInitialized && !_connectedBtIds.Contains(d.Id))
                    {
                        double? battery = null;
                        if (d.Properties.TryGetValue("{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2", out var battVal) && battVal != null)
                        {
                            battery = Convert.ToDouble(battVal);
                        }

                        eventsToEmit.Add(new HudEventDto
                        {
                            Kind = "bluetooth",
                            Title = string.IsNullOrWhiteSpace(d.Name) ? "蓝牙设备已连接" : d.Name,
                            Subtitle = battery.HasValue ? $"已连接 · 电量 {battery:0}%" : "蓝牙已连接",
                            Value = battery,
                            Accent = "#38bdf8",
                            DurationMs = 2800
                        });
                    }
                }

                _connectedBtIds.Clear();
                foreach (var id in currentSet) _connectedBtIds.Add(id);
                _btInitialized = true;
            }

            foreach (var ev in eventsToEmit)
            {
                Emit(ev);
            }
        }
        catch
        {
            lock (_btLock) { _btInitialized = true; }
        }
        finally
        {
            Interlocked.Exchange(ref _pollingBt, 0);
        }
    }

    public void Emit(HudEventDto dto)
    {
        if (_disposed) return;
        HudTriggered?.Invoke(dto);
    }

    public void Dispose()
    {
        _disposed = true;
        _pollTimer.Dispose();
        _bluetoothTimer.Dispose();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;

        try
        {
            lock (_audioLock)
            {
                if (_audioDevice?.AudioEndpointVolume != null)
                {
                    try { _audioDevice.AudioEndpointVolume.OnVolumeNotification -= OnVolumeNotification; } catch { }
                }
                _audioDevice?.Dispose();
                _audioDevice = null;

                if (_deviceEnumerator != null)
                {
                    try { _deviceEnumerator.UnregisterEndpointNotificationCallback(this); } catch { }
                    _deviceEnumerator.Dispose();
                    _deviceEnumerator = null;
                }
            }
        }
        catch { }

        try
        {
            _brightnessWatcher?.Stop();
            _brightnessWatcher?.Dispose();
        }
        catch { }
    }
}
