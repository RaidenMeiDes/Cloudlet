import { Activity, Disc3, FolderKanban, Pin, Settings, Sparkles } from 'lucide-react';
import {
  DEFAULT_CONFIG,
  HardwareStats,
  HudEvent,
  MediaState,
  NoteItem,
  PomodoroState,
  ShelfItem,
  ClipboardItem,
} from '../types/ipc';
import { CompactPill } from './CompactPill';
import { HudToastView } from './HudToastView';
import { MediaPanel } from './MediaPanel';
import { MonitorPanel } from './MonitorPanel';
import { ShelfPanel } from './ShelfPanel';
import { ToolsPanel } from './ToolsPanel';
import { SettingsApp } from './SettingsApp';

const DEMO_SPECTRUM = [
  0.32, 0.56, 0.78, 0.92, 0.68, 0.85, 0.95, 0.72, 0.6, 0.82, 0.74, 0.58, 0.66, 0.52, 0.44, 0.59, 0.48, 0.36, 0.28,
  0.22,
];

const DEMO_MEDIA: MediaState = {
  hasMedia: true,
  isPlaying: true,
  activeSessionId: 'cloudmusic',
  sessions: [
    { id: 'cloudmusic', appName: '网易云音乐', title: '晴天', isPlaying: true, isActive: true },
    { id: 'msedge', appName: 'Edge', title: 'Bilibili', isPlaying: false, isActive: false },
  ],
  title: 'Cloud Nine (Acoustic)',
  artist: 'Sora & Lumi',
  album: 'Skyline Reverie',
  sourceApp: '网易云音乐',
  accentColor: '#3b82f6',
  positionSec: 128,
  durationSec: 236,
  canSkipNext: true,
  canSkipPrev: true,
};

const DEMO_HARDWARE: HardwareStats = {
  cpuUsage: 24,
  cpuTemp: 52,
  ramUsedGb: 14.6,
  ramTotalGb: 32.0,
  ramUsage: 46,
  gpuName: 'NVIDIA GeForce RTX 4070',
  gpuUsage: 38,
  gpuTemp: 49,
  netDownBps: 13_421_772,
  netUpBps: 2_304_000,
  isAdminSensorActive: false,
  isElevated: false,
};

const DEMO_SHELF: ShelfItem[] = [
  {
    id: '1',
    name: 'Cloudlet_Design_v2.fig',
    path: 'D:\\Projects\\Cloudlet_Design_v2.fig',
    kind: 'file',
    isCachedTemp: false,
    exists: true,
    sizeBytes: 4_820_000,
    addedAt: Date.now(),
  },
  {
    id: '2',
    name: 'clip_20261201.png',
    path: 'C:\\Cache\\clip_20261201.png',
    kind: 'image',
    isCachedTemp: true,
    exists: true,
    sizeBytes: 642_000,
    addedAt: Date.now(),
  },
  {
    id: '3',
    name: 'Release_Assets',
    path: 'D:\\Projects\\Release_Assets',
    kind: 'folder',
    isCachedTemp: false,
    exists: true,
    sizeBytes: 0,
    addedAt: Date.now(),
  },
  {
    id: '4',
    name: 'meeting_notes.txt',
    path: 'C:\\Cache\\meeting_notes.txt',
    kind: 'text',
    isCachedTemp: true,
    exists: true,
    sizeBytes: 2_480,
    addedAt: Date.now(),
  },
];

const DEMO_CLIPBOARD: ClipboardItem[] = [
  { id: 'c1', kind: 'text', text: 'https://github.com/RaidenMeiDes/Cloudlet', pinned: true, timestamp: Date.now() },
  { id: 'c2', kind: 'text', text: 'dotnet publish -c Release -o dist/Cloudlet', pinned: false, timestamp: Date.now() },
];

const DEMO_NOTES: NoteItem[] = [
  { id: 'n1', text: '发布 Cloudlet v1.1.0 到 GitHub', done: true, createdAt: Date.now() },
  { id: 'n2', text: '补充晨光云白与极光柔雾预览截图', done: false, createdAt: Date.now() },
];

const DEMO_POMODORO: PomodoroState = {
  running: true,
  totalSeconds: 25 * 60,
  remainingSeconds: 18 * 60 + 42,
  label: '专注 25m',
};

const PEARL_SURFACE = {
  background:
    'linear-gradient(155deg, rgba(255,255,255,0.96) 0%, rgba(240,245,255,0.93) 55%, rgba(246,240,255,0.93) 100%)',
  border: '1px solid rgba(99, 102, 241, 0.22)',
  boxShadow: '0 18px 44px rgba(15, 23, 42, 0.14), inset 0 1px 0 rgba(255, 255, 255, 0.95)',
};

const GLASS_SURFACE = {
  background:
    'linear-gradient(145deg, rgba(235,244,255,0.88) 0%, rgba(224,236,255,0.84) 50%, rgba(237,233,254,0.86) 100%)',
  border: '1px solid rgba(255, 255, 255, 0.82)',
  boxShadow: '0 18px 42px rgba(30, 58, 138, 0.16), inset 0 1px 0 rgba(255, 255, 255, 0.95)',
};

const AURORA_SURFACE = {
  background: 'linear-gradient(140deg, rgba(44,58,96,0.94) 0%, rgba(36,48,82,0.94) 52%, rgba(62,46,94,0.94) 100%)',
  border: '1px solid rgba(165, 196, 255, 0.30)',
  boxShadow: '0 20px 46px rgba(15, 23, 42, 0.36), inset 0 1px 0 rgba(255, 255, 255, 0.24)',
};

function ExpandedChrome({
  activeTab,
  isLight,
  surface,
  children,
}: {
  activeTab: 'media' | 'monitor' | 'shelf' | 'tools';
  isLight: boolean;
  surface: React.CSSProperties;
  children: React.ReactNode;
}) {
  const tabs = [
    { id: 'media', label: '媒体', icon: Disc3 },
    { id: 'monitor', label: '监控', icon: Activity },
    { id: 'shelf', label: '暂存架', icon: FolderKanban },
    { id: 'tools', label: '效率', icon: Sparkles },
  ] as const;

  return (
    <div
      style={surface}
      className="flex h-[248px] w-[472px] flex-col overflow-hidden rounded-[24px] px-4 pt-3 pb-3.5"
    >
      <div className="mb-2.5 flex items-center justify-between">
        <div
          className={`flex items-center gap-1 rounded-full p-0.5 ${
            isLight ? 'bg-indigo-950/[0.06] ring-1 ring-indigo-950/[0.05]' : 'bg-white/[0.08]'
          }`}
        >
          {tabs.map(({ id, label, icon: Icon }) => {
            const active = activeTab === id;
            return (
              <span
                key={id}
                className={`flex items-center gap-1 rounded-full px-2.5 py-1 text-[11px] font-medium ${
                  active
                    ? isLight
                      ? 'bg-gradient-to-r from-sky-500 to-indigo-500 text-white shadow-sm'
                      : 'bg-gradient-to-r from-sky-400/30 to-violet-400/30 text-white ring-1 ring-white/25'
                    : isLight
                      ? 'text-slate-600'
                      : 'text-white/70'
                }`}
              >
                <Icon className="h-3 w-3" />
                {label}
              </span>
            );
          })}
        </div>
        <div className="flex items-center gap-1">
          <span className={`flex h-7 w-7 items-center justify-center rounded-full ${isLight ? 'text-slate-500' : 'text-white/60'}`}>
            <Pin className="h-3.5 w-3.5" />
          </span>
          <span className={`flex h-7 w-7 items-center justify-center rounded-full ${isLight ? 'text-slate-500' : 'text-white/60'}`}>
            <Settings className="h-3.5 w-3.5" />
          </span>
        </div>
      </div>
      <div className="flex-1 overflow-hidden">{children}</div>
    </div>
  );
}

export function ShowcaseGallery({ hash }: { hash: string }) {
  const params = new URLSearchParams(hash.split('?')[1] || '');
  const view = params.get('view') || 'hero';

  if (view === 'settings') {
    return (
      <div
        className="flex h-full w-full items-center justify-center p-8"
        style={{
          background: 'linear-gradient(135deg, #DBEAFE 0%, #EEF2FF 48%, #F3E8FF 100%)',
        }}
      >
        <div className="h-[720px] w-[960px] overflow-hidden rounded-2xl border border-white/80 shadow-2xl shadow-indigo-900/15">
          <SettingsApp />
        </div>
      </div>
    );
  }

  if (view === 'modules') {
    const hudVol: HudEvent = { id: 'h1', kind: 'volume', title: '系统音量', value: 72, accent: '#3b82f6', durationMs: 2000 };
    const hudBt: HudEvent = { id: 'h2', kind: 'bluetooth', title: 'CloudPods Pro', subtitle: '已连接 · 电量 94%', value: 94, accent: '#0ea5e9', durationMs: 2500 };
    const hudIme: HudEvent = { id: 'h3', kind: 'ime', title: '中文输入', subtitle: '中', accent: '#6366f1', durationMs: 1500 };

    return (
      <div
        className="flex h-full w-full flex-col items-center justify-center gap-6 p-8"
        style={{
          background: 'linear-gradient(135deg, #E0F2FE 0%, #EDE9FE 52%, #FCE7F3 100%)',
        }}
      >
        <div className="grid grid-cols-2 gap-6">
          <div className="space-y-2">
            <div className="pl-2 text-[12px] font-semibold tracking-wide text-slate-600">硬件性能监控 · 晨光云白</div>
            <ExpandedChrome activeTab="monitor" isLight={true} surface={PEARL_SURFACE}>
              <MonitorPanel hardware={DEMO_HARDWARE} isLight={true} />
            </ExpandedChrome>
          </div>

          <div className="space-y-2">
            <div className="pl-2 text-[12px] font-semibold tracking-wide text-slate-600">智能文件暂存架 · Fluent 冰晶</div>
            <ExpandedChrome activeTab="shelf" isLight={true} surface={GLASS_SURFACE}>
              <ShelfPanel items={DEMO_SHELF} dragHovering={false} isLight={true} />
            </ExpandedChrome>
          </div>

          <div className="space-y-2">
            <div className="pl-2 text-[12px] font-semibold tracking-wide text-slate-600">效率小工具 · 极光柔雾</div>
            <ExpandedChrome activeTab="tools" isLight={false} surface={AURORA_SURFACE}>
              <ToolsPanel
                config={DEFAULT_CONFIG}
                pomodoro={DEMO_POMODORO}
                onPomodoroChange={() => {}}
                clipboard={DEMO_CLIPBOARD}
                notes={DEMO_NOTES}
                isLight={false}
                onInputFocusChange={() => {}}
              />
            </ExpandedChrome>
          </div>

          <div className="space-y-2">
            <div className="pl-2 text-[12px] font-semibold tracking-wide text-slate-600">系统事件动态 HUD · 多主题实时弹窗</div>
            <div className="flex h-[248px] w-[472px] flex-col items-center justify-center gap-4 rounded-[24px] border border-white/60 bg-white/40 backdrop-blur-md">
              <div style={PEARL_SURFACE} className="h-[48px] w-[320px] rounded-full">
                <HudToastView hud={hudVol} isLight={true} />
              </div>
              <div style={GLASS_SURFACE} className="h-[48px] w-[320px] rounded-full">
                <HudToastView hud={hudBt} isLight={true} />
              </div>
              <div style={AURORA_SURFACE} className="h-[48px] w-[320px] rounded-full">
                <HudToastView hud={hudIme} isLight={false} />
              </div>
            </div>
          </div>
        </div>
      </div>
    );
  }

  // Hero showcase: 3 theme compact pills + expanded Pearl Media & Spectrum panel
  return (
    <div
      className="relative flex h-full w-full flex-col items-center justify-between overflow-hidden px-10 py-9"
      style={{
        background: 'linear-gradient(135deg, #BAE6FD 0%, #DDD6FE 48%, #FBCFE8 100%)',
      }}
    >
      {/* Decorative soft sky clouds */}
      <div className="pointer-events-none absolute -top-24 -left-24 h-80 w-80 rounded-full bg-white/45 blur-3xl" />
      <div className="pointer-events-none absolute -right-24 -bottom-24 h-96 w-96 rounded-full bg-sky-200/50 blur-3xl" />

      {/* Top row: 3 Theme Compact Pills */}
      <div className="relative z-10 flex w-full max-w-[1040px] items-center justify-around gap-4">
        <div className="flex flex-col items-center gap-2">
          <div style={PEARL_SURFACE} className="h-[38px] w-[252px] rounded-full">
            <CompactPill
              config={{ ...DEFAULT_CONFIG, theme: 'pearl' }}
              media={DEMO_MEDIA}
              staticSpectrum={DEMO_SPECTRUM}
              hardware={DEMO_HARDWARE}
              pomodoro={{ ...DEMO_POMODORO, running: false }}
              isLight={true}
              slimMode={false}
            />
          </div>
          <span className="text-[11px] font-semibold text-slate-600">晨光云白 · 播放紧凑态</span>
        </div>

        <div className="flex flex-col items-center gap-2">
          <div style={GLASS_SURFACE} className="h-[38px] w-[210px] rounded-full">
            <CompactPill
              config={{ ...DEFAULT_CONFIG, theme: 'glass' }}
              media={{ ...DEMO_MEDIA, hasMedia: false, isPlaying: false }}
              staticSpectrum={[]}
              hardware={DEMO_HARDWARE}
              pomodoro={{ ...DEMO_POMODORO, running: false }}
              isLight={true}
              slimMode={false}
            />
          </div>
          <span className="text-[11px] font-semibold text-slate-600">Fluent 冰晶 · 待机网速态</span>
        </div>

        <div className="flex flex-col items-center gap-2">
          <div style={AURORA_SURFACE} className="h-[38px] w-[210px] rounded-full">
            <CompactPill
              config={{ ...DEFAULT_CONFIG, theme: 'aurora' }}
              media={{ ...DEMO_MEDIA, hasMedia: false, isPlaying: false }}
              staticSpectrum={[]}
              hardware={DEMO_HARDWARE}
              pomodoro={DEMO_POMODORO}
              isLight={false}
              slimMode={false}
            />
          </div>
          <span className="text-[11px] font-semibold text-slate-600">极光柔雾 · 番茄钟联动态</span>
        </div>
      </div>

      {/* Center hero: Expanded Pearl Media + Aurora Monitor side-by-side */}
      <div className="relative z-10 flex items-center justify-center gap-7">
        <ExpandedChrome activeTab="media" isLight={true} surface={PEARL_SURFACE}>
          <MediaPanel config={DEFAULT_CONFIG} media={DEMO_MEDIA} staticSpectrum={DEMO_SPECTRUM} isLight={true} />
        </ExpandedChrome>

        <ExpandedChrome activeTab="monitor" isLight={false} surface={AURORA_SURFACE}>
          <MonitorPanel hardware={DEMO_HARDWARE} isLight={false} />
        </ExpandedChrome>
      </div>

      {/* Bottom brand tagline */}
      <div className="relative z-10 flex items-center gap-3 rounded-full border border-white/70 bg-white/55 px-5 py-2 shadow-sm backdrop-blur-md">
        <span className="text-[14px] font-bold tracking-tight text-slate-900">☁️ Cloudlet（云檐）</span>
        <span className="text-slate-400">·</span>
        <span className="text-[12px] font-medium text-slate-600">
          Windows 10/11 明亮通透顶部灵动伴侣 · Start11 & Wallpaper Engine 零冲突
        </span>
      </div>
    </div>
  );
}
