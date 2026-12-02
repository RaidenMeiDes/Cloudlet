import { useCallback, useEffect, useRef, useState } from 'react';
import {
  Activity,
  Bell,
  Cloud,
  Monitor,
  Palette,
  Power,
  RefreshCw,
  RotateCcw,
  ShieldAlert,
  ShieldCheck,
  Sliders,
} from 'lucide-react';
import { AppConfig, DEFAULT_CONFIG, HardwareStats, MonitorInfo } from '../types/ipc';
import { HostMessage, postToHost, useHostEvents } from '../hooks/useHostBridge';

type SettingsSection = 'appearance' | 'interaction' | 'modules' | 'system';

export function SettingsApp() {
  const [section, setSection] = useState<SettingsSection>('appearance');
  const [config, setConfig] = useState<AppConfig>(DEFAULT_CONFIG);
  const [monitors, setMonitors] = useState<MonitorInfo[]>([]);
  const [isElevated, setIsElevated] = useState(false);
  const [hardware, setHardware] = useState<HardwareStats | null>(null);
  const [appVersion, setAppVersion] = useState('1.1.0');

  const configRef = useRef<AppConfig>(DEFAULT_CONFIG);
  const saveTimerRef = useRef<number | null>(null);
  const pendingSaveRef = useRef<AppConfig | null>(null);

  const flushPendingSave = useCallback(() => {
    if (saveTimerRef.current) {
      window.clearTimeout(saveTimerRef.current);
      saveTimerRef.current = null;
    }
    if (pendingSaveRef.current) {
      const toSave = pendingSaveRef.current;
      pendingSaveRef.current = null;
      postToHost('config:save', toSave);
    }
  }, []);

  useEffect(() => {
    return () => flushPendingSave();
  }, [flushPendingSave]);

  const onHostMessage = useCallback((msg: HostMessage) => {
    if (msg.type === 'settings:init') {
      const data = msg.payload as {
        config: AppConfig;
        monitors: MonitorInfo[];
        isElevated: boolean;
        hardware?: HardwareStats;
        version?: string;
      };
      if (data.config) {
        configRef.current = data.config;
        setConfig(data.config);
      }
      if (data.monitors) setMonitors(data.monitors);
      setIsElevated(Boolean(data.isElevated));
      if (data.hardware) setHardware(data.hardware);
      if (data.version) setAppVersion(data.version);
    } else if (msg.type === 'config:update') {
      const incoming = msg.payload as AppConfig;
      configRef.current = incoming;
      setConfig(incoming);
    } else if (msg.type === 'monitors:update') {
      setMonitors(msg.payload as MonitorInfo[]);
    }
  }, []);

  useHostEvents(onHostMessage);

  useEffect(() => {
    postToHost('settings:ready');
  }, []);

  const applyPartialUpdate = useCallback((partial: Partial<AppConfig>, debounce = false) => {
    const next: AppConfig = { ...configRef.current, ...partial };
    configRef.current = next;
    setConfig(() => next);

    if (debounce) {
      pendingSaveRef.current = next;
      if (saveTimerRef.current) window.clearTimeout(saveTimerRef.current);
      saveTimerRef.current = window.setTimeout(() => {
        saveTimerRef.current = null;
        if (pendingSaveRef.current) {
          const latest = pendingSaveRef.current;
          pendingSaveRef.current = null;
          postToHost('config:save', latest);
        }
      }, 150);
    } else {
      if (saveTimerRef.current) {
        window.clearTimeout(saveTimerRef.current);
        saveTimerRef.current = null;
      }
      pendingSaveRef.current = null;
      postToHost('config:save', next);
    }
  }, []);

  const patch = <K extends keyof AppConfig>(key: K, value: AppConfig[K]) => {
    applyPartialUpdate({ [key]: value } as Partial<AppConfig>, false);
  };

  const patchDebounced = <K extends keyof AppConfig>(key: K, value: AppConfig[K]) => {
    applyPartialUpdate({ [key]: value } as Partial<AppConfig>, true);
  };

  return (
    <div className="flex h-full w-full bg-gradient-to-br from-[#F4F7FC] via-[#F7F9FF] to-[#EEF2FF] text-slate-800">
      {/* Bright frosted sidebar */}
      <aside className="flex w-56 shrink-0 flex-col justify-between border-r border-slate-200/80 bg-white/80 p-4 backdrop-blur-xl">
        <div>
          <div className="mb-6 flex items-center gap-2.5 px-2">
            <div className="flex h-9 w-9 items-center justify-center rounded-2xl bg-gradient-to-br from-sky-400 via-sky-500 to-indigo-500 shadow-md shadow-sky-500/25">
              <Cloud className="h-4.5 w-4.5 text-white" />
            </div>
            <div>
              <div className="text-[14.5px] font-bold tracking-tight text-slate-900">Cloudlet</div>
              <div className="select-text text-[10.5px] font-medium text-slate-400">云檐 · v{appVersion}</div>
            </div>
          </div>

          <nav className="space-y-1">
            {(
              [
                { id: 'appearance', label: '外观与材质', icon: Palette },
                { id: 'interaction', label: '交互与多屏避让', icon: Sliders },
                { id: 'modules', label: '功能模块与安全', icon: Activity },
                { id: 'system', label: '系统与关于', icon: Monitor },
              ] as const
            ).map(({ id, label, icon: Icon }) => {
              const active = section === id;
              return (
                <button
                  key={id}
                  onClick={() => setSection(id)}
                  className={`flex w-full items-center gap-2.5 rounded-xl px-3 py-2.5 text-[13px] font-medium transition ${
                    active
                      ? 'bg-gradient-to-r from-sky-500/15 to-indigo-500/15 text-indigo-700 shadow-xs ring-1 ring-indigo-500/20'
                      : 'text-slate-600 hover:bg-slate-100/90 hover:text-slate-900'
                  }`}
                >
                  <Icon className={`h-4 w-4 ${active ? 'text-indigo-600' : 'text-slate-400'}`} />
                  {label}
                </button>
              );
            })}
          </nav>
        </div>

        <div className="space-y-2 border-t border-slate-200/80 pt-3">
          <button
            onClick={() => postToHost('hud:test')}
            className="flex w-full items-center justify-center gap-1.5 rounded-xl border border-sky-200/80 bg-sky-50/90 py-2 text-[12px] font-semibold text-sky-700 transition hover:bg-sky-100"
          >
            <Bell className="h-3.5 w-3.5 text-sky-600" />
            测试动态 HUD 弹窗
          </button>
          <button
            onClick={() => postToHost('app:exit')}
            className="flex w-full items-center justify-center gap-1.5 rounded-xl border border-rose-200/80 bg-rose-50/80 py-2 text-[12px] font-semibold text-rose-600 transition hover:bg-rose-100"
          >
            <Power className="h-3.5 w-3.5" />
            退出 Cloudlet
          </button>
        </div>
      </aside>

      {/* Main content */}
      <main className="settings-scroll flex-1 overflow-y-auto p-7">
        {section === 'appearance' && (
          <div className="mx-auto max-w-2xl space-y-6">
            <SectionHeader title="外观与材质" desc="支持明亮云白、极光柔雾、冰晶玻璃等 5 套通透材质，实时预览生效。" />

            {/* 5 Theme presets */}
            <div className="grid grid-cols-3 gap-3">
              {(
                [
                  {
                    id: 'pearl',
                    name: '晨光云白',
                    desc: '通透奶油白 + 柔和高光',
                    preview: 'bg-gradient-to-br from-white via-sky-50 to-violet-50 border-indigo-200',
                    dot: 'bg-gradient-to-r from-sky-500 to-indigo-500',
                  },
                  {
                    id: 'glass',
                    name: 'Fluent 冰晶',
                    desc: '清透冰蓝磨砂玻璃质感',
                    preview: 'bg-gradient-to-br from-sky-100/90 via-blue-100/80 to-violet-100/90 border-white',
                    dot: 'bg-gradient-to-r from-sky-500 to-cyan-400',
                  },
                  {
                    id: 'aurora',
                    name: '极光柔雾',
                    desc: '蓝紫流光通透微亮质感',
                    preview: 'bg-gradient-to-br from-[#2C3A60] via-[#283456] to-[#3E2E5E] border-indigo-300/40',
                    dot: 'bg-gradient-to-r from-sky-300 to-fuchsia-300',
                  },
                  {
                    id: 'adaptive',
                    name: '系统自适应',
                    desc: '亮色切云白 / 暗色切极光',
                    preview: 'bg-gradient-to-r from-white via-sky-100 to-[#33416B] border-sky-300/60',
                    dot: 'bg-sky-500',
                  },
                  {
                    id: 'oled',
                    name: '深邃夜曜',
                    desc: '经典低亮度深色胶囊',
                    preview: 'bg-gradient-to-b from-[#1A1F2E] to-[#0E111B] border-slate-700',
                    dot: 'bg-sky-400',
                  },
                ] as const
              ).map((t) => {
                const selected = config.theme === t.id;
                return (
                  <button
                    key={t.id}
                    onClick={() => patch('theme', t.id)}
                    className={`rounded-2xl border p-3 text-left transition ${
                      selected
                        ? 'border-indigo-500 bg-white shadow-md shadow-indigo-500/10 ring-2 ring-indigo-500/20'
                        : 'border-slate-200/80 bg-white/75 hover:bg-white hover:shadow-xs'
                    }`}
                  >
                    <div className={`mb-2.5 flex h-10 items-center justify-center rounded-xl border shadow-inner ${t.preview}`}>
                      <div className={`h-2.5 w-14 rounded-full ${t.dot}`} />
                    </div>
                    <div className="flex items-center justify-between">
                      <span className="text-[13px] font-semibold text-slate-900">{t.name}</span>
                      {selected && (
                        <span className="rounded-full bg-indigo-500/12 px-1.5 py-0.5 text-[9.5px] font-semibold text-indigo-600">
                          当前
                        </span>
                      )}
                    </div>
                    <div className="mt-0.5 text-[11px] text-slate-500">{t.desc}</div>
                  </button>
                );
              })}
            </div>

            <CardGroup>
              <SliderRow
                label="胶囊不透明度"
                value={Math.round(config.opacity * 100)}
                min={55}
                max={100}
                unit="%"
                onChange={(v) => patchDebounced('opacity', v / 100)}
              />
              <SliderRow
                label="展开面板圆角"
                value={config.cornerRadius}
                min={14}
                max={34}
                unit="px"
                onChange={(v) => patchDebounced('cornerRadius', v)}
              />
              <SliderRow
                label="整体缩放比例"
                value={Math.round(config.scale * 100)}
                min={85}
                max={120}
                unit="%"
                onChange={(v) => patchDebounced('scale', v / 100)}
              />
              <SliderRow
                label="顶部悬停边距"
                value={config.topOffset}
                min={2}
                max={24}
                unit="px"
                onChange={(v) => patchDebounced('topOffset', v)}
              />
            </CardGroup>

            <CardGroup>
              <div className="flex items-center justify-between py-0.5">
                <div>
                  <div className="text-[13px] font-semibold text-slate-800">待机紧凑态微指标</div>
                  <div className="text-[11.5px] text-slate-500">没有音乐播放时，时钟旁展示的一项轻量化指标</div>
                </div>
                <select
                  value={config.idleMetric}
                  onChange={(e) => patch('idleMetric', e.target.value as AppConfig['idleMetric'])}
                  className="rounded-xl border border-slate-200 bg-slate-50 px-3 py-1.5 text-[12.5px] font-medium text-slate-700 outline-none focus:border-indigo-400"
                >
                  <option value="net">实时下载网速</option>
                  <option value="cpu">CPU 占用率</option>
                  <option value="ram">内存占用率</option>
                  <option value="none">极简纯时钟</option>
                </select>
              </div>
            </CardGroup>
          </div>
        )}

        {section === 'interaction' && (
          <div className="mx-auto max-w-2xl space-y-6">
            <SectionHeader title="交互与多屏避让" desc="针对最大化浏览器标签页、全屏游戏与多显示器环境的智能优化。" />

            <CardGroup>
              <div className="flex items-center justify-between py-0.5">
                <div>
                  <div className="text-[13px] font-semibold text-slate-800">灵动岛展开方式</div>
                  <div className="text-[11.5px] text-slate-500">中键点胶囊播/停，右键点胶囊呼出快捷操作条</div>
                </div>
                <select
                  value={config.triggerMode}
                  onChange={(e) => patch('triggerMode', e.target.value as AppConfig['triggerMode'])}
                  className="rounded-xl border border-slate-200 bg-slate-50 px-3 py-1.5 text-[12.5px] font-medium text-slate-700 outline-none focus:border-indigo-400"
                >
                  <option value="hover">防误触悬停展开</option>
                  <option value="click">仅点击展开</option>
                </select>
              </div>

              {config.triggerMode === 'hover' && (
                <SliderRow
                  label="悬停防误触延迟"
                  value={config.hoverDelayMs}
                  min={50}
                  max={500}
                  unit="ms"
                  onChange={(v) => patchDebounced('hoverDelayMs', v)}
                />
              )}

              <ToggleRow
                label="锁定位置（禁止拖动）"
                desc="关闭后可按住紧凑胶囊或展开顶栏自由拖动到屏幕任意位置，自动磁吸居中"
                checked={config.lockPosition ?? false}
                onChange={(v) => patch('lockPosition', v)}
              />
              <div className="flex items-center justify-between border-t border-slate-100 pt-3">
                <div>
                  <div className="text-[13px] font-semibold text-slate-800">当前位置偏移</div>
                  <div className="select-text text-[11.5px] text-slate-500">
                    水平 X: {config.offsetX ?? 0}px · 垂直 Y: {config.offsetY ?? 0}px
                  </div>
                </div>
                <button
                  onClick={() => applyPartialUpdate({ offsetX: 0, offsetY: 0 }, false)}
                  disabled={(config.offsetX ?? 0) === 0 && (config.offsetY ?? 0) === 0}
                  className="flex items-center gap-1.5 rounded-xl border border-slate-200 bg-slate-50 px-3 py-1.5 text-[12px] font-medium text-slate-700 transition hover:bg-slate-100 disabled:opacity-45"
                >
                  <RotateCcw className="h-3.5 w-3.5" />
                  重置顶部居中
                </button>
              </div>
              <ToggleRow
                label="胶囊滚轮调音量"
                desc="鼠标停在紧凑胶囊上滚动滚轮直接调节系统音量"
                checked={config.scrollVolume}
                onChange={(v) => patch('scrollVolume', v)}
              />
              <ToggleRow
                label="全屏游戏 / 视频自动隐藏"
                desc="检测到全屏独占游戏或全屏视频时完全隐藏且穿透鼠标"
                checked={config.hideOnFullscreen}
                onChange={(v) => patch('hideOnFullscreen', v)}
              />
              <ToggleRow
                label="最大化窗口智能避让"
                desc="前台窗口最大化时自动缩为顶部极细小条，不遮挡浏览器标签页"
                checked={config.avoidMaximized}
                onChange={(v) => patch('avoidMaximized', v)}
              />
            </CardGroup>

            <CardGroup>
              <div className="flex items-center justify-between py-0.5">
                <div>
                  <div className="text-[13px] font-semibold text-slate-800">多显示器显示策略</div>
                  <div className="text-[11.5px] text-slate-500">自动适配不同屏幕的 DPI 缩放与全屏检测</div>
                </div>
                <div className="flex items-center gap-2">
                  <select
                    value={config.monitorMode}
                    onChange={(e) => {
                      const mode = e.target.value as AppConfig['monitorMode'];
                      applyPartialUpdate(
                        {
                          monitorMode: mode,
                          monitorDeviceName:
                            mode === 'specific' && !configRef.current.monitorDeviceName && monitors.length > 0
                              ? monitors[0].deviceName
                              : configRef.current.monitorDeviceName,
                        },
                        false
                      );
                    }}
                    className="rounded-xl border border-slate-200 bg-slate-50 px-3 py-1.5 text-[12.5px] font-medium text-slate-700 outline-none focus:border-indigo-400"
                  >
                    <option value="primary">固定在主显示器</option>
                    <option value="follow">跟随鼠标所在屏幕</option>
                    <option value="specific">指定显示器</option>
                  </select>
                  <button
                    onClick={() => postToHost('monitors:refresh')}
                    className="rounded-xl border border-slate-200 bg-slate-50 p-2 text-slate-600 hover:bg-slate-100"
                    title="刷新显示器列表"
                  >
                    <RefreshCw className="h-3.5 w-3.5" />
                  </button>
                </div>
              </div>

              {config.monitorMode === 'specific' && (
                <div className="flex items-center justify-between border-t border-slate-100 pt-3">
                  <span className="text-[12.5px] font-medium text-slate-700">选择目标显示器</span>
                  <select
                    value={config.monitorDeviceName}
                    onChange={(e) => patch('monitorDeviceName', e.target.value)}
                    className="rounded-xl border border-slate-200 bg-slate-50 px-3 py-1.5 text-[12.5px] text-slate-700 outline-none"
                  >
                    {monitors.map((m) => (
                      <option key={m.deviceName} value={m.deviceName}>
                        {m.label}
                      </option>
                    ))}
                  </select>
                </div>
              )}

              <div className="flex items-center justify-between border-t border-slate-100 pt-3">
                <div>
                  <div className="text-[13px] font-semibold text-slate-800">全局唤出快捷键</div>
                  <div className="text-[11.5px] text-slate-500">随时展开或收起灵动岛</div>
                </div>
                <select
                  value={config.hotkey}
                  onChange={(e) => patch('hotkey', e.target.value)}
                  className="rounded-xl border border-slate-200 bg-slate-50 px-3 py-1.5 text-[12.5px] font-medium text-slate-700 outline-none focus:border-indigo-400"
                >
                  <option value="Alt+Space">Alt + Space</option>
                  <option value="Win+Alt+D">Win + Alt + D</option>
                  <option value="Ctrl+Alt+I">Ctrl + Alt + I</option>
                  <option value="Alt+Q">Alt + Q</option>
                </select>
              </div>
            </CardGroup>
          </div>
        )}

        {section === 'modules' && (
          <div className="mx-auto max-w-2xl space-y-6">
            <SectionHeader title="功能模块与传感器安全" desc="按需开关全部模块，默认零管理员权限运行，保护游戏反作弊安全。" />

            <CardGroup>
              <ToggleRow
                label="媒体控制 (Windows SMTC)"
                desc="兼容网易云音乐、QQ音乐、Spotify、Edge/Chrome 等，支持多媒体源切换"
                checked={config.enableMedia}
                onChange={(v) => patch('enableMedia', v)}
              />
              <ToggleRow
                label="实时音频频谱 (WASAPI Loopback)"
                desc="20 段对数平滑音频律动柱，静音 10 秒自动休眠零耗电"
                checked={config.enableSpectrum}
                onChange={(v) => patch('enableSpectrum', v)}
              />
              <ToggleRow
                label="系统事件动态 HUD"
                desc="音量、亮度、蓝牙连接/电量、大小写/输入法、电源提示（与原生弹窗共存）"
                checked={config.enableSystemHud}
                onChange={(v) => patch('enableSystemHud', v)}
              />
              <ToggleRow
                label="硬件性能监控 (CPU / GPU / 内存 / 网速)"
                desc="展开监控面板与待机微指标数据源，关闭后停止后台采样"
                checked={config.enableHardware}
                onChange={(v) => patch('enableHardware', v)}
              />
              <ToggleRow
                label="文件暂存架 (File Shelf)"
                desc="拖入本地文件存引用，支持剪贴板一键粘贴与多文件批量拖出"
                checked={config.enableShelf}
                onChange={(v) => patch('enableShelf', v)}
              />
              <ToggleRow
                label="退出时清理暂存架临时缓存"
                desc="仅清理网页图片/文本片段缓存，绝不删除本地原文件"
                checked={config.clearTempShelfOnExit}
                onChange={(v) => patch('clearTempShelfOnExit', v)}
              />
              <ToggleRow
                label="番茄钟 / 倒计时"
                desc="关闭后立即终止运行中的倒计时，并在效率面板中隐藏番茄钟"
                checked={config.enablePomodoro ?? true}
                onChange={(v) => patch('enablePomodoro', v)}
              />
              <ToggleRow
                label="快捷便签 / 待办"
                desc="在效率面板中记录即时灵感与待办事项"
                checked={config.enableNotes ?? true}
                onChange={(v) => patch('enableNotes', v)}
              />
              <ToggleRow
                label="剪贴板历史抽屉"
                desc="记录最近 30 条文字与截图，支持置顶与隐私暂停"
                checked={config.enableClipboard}
                onChange={(v) => patch('enableClipboard', v)}
              />
              <ToggleRow
                label="退出时自动清空剪贴板历史"
                desc="保护隐私，退出软件后不保留剪贴板记录"
                checked={config.clearClipboardOnExit}
                onChange={(v) => patch('clearClipboardOnExit', v)}
              />
            </CardGroup>

            {/* Hardware & Admin Sensor Card */}
            <div className="space-y-3 rounded-2xl border border-slate-200/90 bg-white p-4 shadow-xs">
              <div className="flex items-start gap-2.5">
                {isElevated && config.enableAdminSensors ? (
                  <ShieldAlert className="mt-0.5 h-5 w-5 shrink-0 text-amber-500" />
                ) : (
                  <ShieldCheck className="mt-0.5 h-5 w-5 shrink-0 text-emerald-600" />
                )}
                <div>
                  <div className="text-[13.5px] font-semibold text-slate-900">
                    硬件传感器权限模式（当前：{isElevated ? '管理员权限' : '安全普通权限'}）
                  </div>
                  <div className="select-text mt-1 text-[11.5px] leading-relaxed text-slate-500">
                    默认普通权限即可安全采集 CPU/内存/网速以及 NVIDIA 用户态 GPU 温度（{hardware?.gpuName || '自动识别显卡'}），
                    <strong className="text-slate-700">零内核驱动、零反作弊风险</strong>。如需额外读取 CPU 封装温度，可手动开启高精度模式并以管理员权限重启。
                  </div>
                </div>
              </div>

              <div className="flex items-center justify-between border-t border-slate-100 pt-3">
                <ToggleRow
                  label="启用管理员高精度传感器（读取 CPU 温度）"
                  desc="游玩带强反作弊的游戏时建议保持关闭"
                  checked={config.enableAdminSensors}
                  onChange={(v) => patch('enableAdminSensors', v)}
                />
              </div>

              {config.enableAdminSensors && !isElevated && (
                <button
                  onClick={() => postToHost('app:restartAdmin')}
                  className="rounded-xl border border-amber-200 bg-amber-50 px-4 py-2 text-[12px] font-semibold text-amber-700 transition hover:bg-amber-100"
                >
                  立即以管理员权限重启以激活 CPU 温度传感器
                </button>
              )}
            </div>
          </div>
        )}

        {section === 'system' && (
          <div className="mx-auto max-w-2xl space-y-6">
            <SectionHeader title="系统与关于" desc="开机自启、配置重置与桌面生态共存说明。" />

            <CardGroup>
              <ToggleRow
                label="随 Windows 开机自动启动"
                desc="写入当前用户注册表启动项，静默驻留顶部"
                checked={config.autostart}
                onChange={(v) => patch('autostart', v)}
              />
              <div className="flex items-center justify-between border-t border-slate-100 pt-3">
                <div>
                  <div className="text-[13px] font-semibold text-slate-800">恢复默认设置</div>
                  <div className="text-[11.5px] text-slate-500">将外观、交互与模块开关重置为出厂推荐值</div>
                </div>
                <button
                  onClick={() => postToHost('config:reset')}
                  className="flex items-center gap-1.5 rounded-xl border border-slate-200 bg-slate-50 px-3 py-1.5 text-[12px] font-medium text-slate-700 hover:bg-slate-100"
                >
                  <RotateCcw className="h-3.5 w-3.5" />
                  重置配置
                </button>
              </div>
            </CardGroup>

            <div className="rounded-2xl border border-emerald-200/80 bg-emerald-50/70 p-4">
              <div className="mb-1 text-[13px] font-semibold text-emerald-800">Start11 & Wallpaper Engine 零冲突架构</div>
              <p className="select-text text-[11.5px] leading-relaxed text-emerald-900/75">
                Cloudlet（云檐）基于 .NET 8 WPF + WebView2 混合架构，不修改任务栏与开始菜单（零冲突 Start11），
                不接管 WorkerW 壁纸层（零冲突 Wallpaper Engine），也不拦截系统原生弹窗。
              </p>
            </div>
          </div>
        )}
      </main>
    </div>
  );
}

function SectionHeader({ title, desc }: { title: string; desc: string }) {
  return (
    <div>
      <h1 className="text-[20px] font-bold tracking-tight text-slate-900">{title}</h1>
      <p className="mt-1 text-[12.5px] text-slate-500">{desc}</p>
    </div>
  );
}

function CardGroup({ children }: { children: React.ReactNode }) {
  return (
    <div className="space-y-3.5 rounded-2xl border border-slate-200/80 bg-white/90 p-4 shadow-xs backdrop-blur">
      {children}
    </div>
  );
}

function ToggleRow({
  label,
  desc,
  checked,
  onChange,
}: {
  label: string;
  desc: string;
  checked: boolean;
  onChange: (val: boolean) => void;
}) {
  return (
    <div className="flex w-full items-center justify-between gap-4">
      <div>
        <div className="text-[13px] font-semibold text-slate-800">{label}</div>
        <div className="text-[11.5px] text-slate-500">{desc}</div>
      </div>
      <button
        onClick={() => onChange(!checked)}
        className={`relative h-6 w-11 shrink-0 rounded-full transition-colors ${
          checked ? 'bg-gradient-to-r from-sky-500 to-indigo-500' : 'bg-slate-200'
        }`}
      >
        <span
          className={`absolute top-0.5 left-0.5 h-5 w-5 rounded-full bg-white shadow-sm transition-transform ${
            checked ? 'translate-x-5' : 'translate-x-0'
          }`}
        />
      </button>
    </div>
  );
}

function SliderRow({
  label,
  value,
  min,
  max,
  unit,
  onChange,
}: {
  label: string;
  value: number;
  min: number;
  max: number;
  unit: string;
  onChange: (val: number) => void;
}) {
  return (
    <div className="space-y-1.5">
      <div className="flex items-center justify-between text-[13px]">
        <span className="font-semibold text-slate-800">{label}</span>
        <span className="font-mono text-[12px] font-semibold text-indigo-600 tabular-nums">
          {value}
          {unit}
        </span>
      </div>
      <input
        type="range"
        min={min}
        max={max}
        value={value}
        onChange={(e) => onChange(Number(e.target.value))}
        className="h-1.5 w-full cursor-pointer accent-indigo-500"
      />
    </div>
  );
}
