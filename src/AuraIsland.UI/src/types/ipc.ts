export interface AppConfig {
  theme: 'pearl' | 'aurora' | 'glass' | 'oled' | 'adaptive';
  opacity: number;
  cornerRadius: number;
  scale: number;
  topOffset: number;
  offsetX: number;
  offsetY: number;
  lockPosition: boolean;
  idleMetric: 'none' | 'net' | 'cpu' | 'ram';
  triggerMode: 'hover' | 'click';
  hoverDelayMs: number;
  scrollVolume: boolean;
  hideOnFullscreen: boolean;
  avoidMaximized: boolean;
  monitorMode: 'primary' | 'follow' | 'specific';
  monitorDeviceName: string;
  hotkey: string;
  autostart: boolean;
  enableMedia: boolean;
  enableSpectrum: boolean;
  enableSystemHud: boolean;
  enableHardware: boolean;
  enableAdminSensors: boolean;
  enableShelf: boolean;
  clearTempShelfOnExit: boolean;
  enableClipboard: boolean;
  enablePomodoro: boolean;
  enableNotes: boolean;
  clearClipboardOnExit: boolean;
  clipboardPaused: boolean;
  language: string;
}

export interface MonitorInfo {
  deviceName: string;
  label: string;
  isPrimary: boolean;
  width: number;
  height: number;
}

export interface MediaSessionInfo {
  id: string;
  appName: string;
  title: string;
  isPlaying: boolean;
  isActive: boolean;
}

export interface MediaState {
  hasMedia: boolean;
  isPlaying: boolean;
  activeSessionId?: string;
  sessions?: MediaSessionInfo[];
  title: string;
  artist: string;
  album: string;
  sourceApp: string;
  thumbnailBase64?: string | null;
  accentColor: string;
  positionSec: number;
  durationSec: number;
  canSkipNext: boolean;
  canSkipPrev: boolean;
}

export interface MediaTimelineUpdate {
  positionSec: number;
  durationSec: number;
  isPlaying: boolean;
}

export interface HudEvent {
  id: string;
  kind: 'volume' | 'brightness' | 'bluetooth' | 'caps' | 'ime' | 'power' | 'timer' | 'info';
  title: string;
  subtitle?: string | null;
  value?: number | null;
  muted?: boolean;
  accent?: string | null;
  durationMs: number;
}

export interface HardwareStats {
  cpuUsage: number;
  cpuTemp?: number | null;
  ramUsedGb: number;
  ramTotalGb: number;
  ramUsage: number;
  gpuName: string;
  gpuUsage?: number | null;
  gpuTemp?: number | null;
  netDownBps: number;
  netUpBps: number;
  isAdminSensorActive: boolean;
  isElevated: boolean;
}

export interface ShelfItem {
  id: string;
  name: string;
  path: string;
  kind: 'file' | 'folder' | 'image' | 'text';
  isCachedTemp: boolean;
  exists: boolean;
  sizeBytes: number;
  thumbnailBase64?: string | null;
  textPreview?: string | null;
  addedAt: number;
}

export interface ClipboardItem {
  id: string;
  kind: 'text' | 'image';
  text?: string | null;
  imageBase64?: string | null;
  pinned: boolean;
  timestamp: number;
}

export interface NoteItem {
  id: string;
  text: string;
  done: boolean;
  createdAt: number;
}

export interface WindowContext {
  isFullscreen: boolean;
  isMaximized: boolean;
  isLightSystemTheme: boolean;
  dragNearTop: boolean;
}

export interface FullStateSnapshot {
  config: AppConfig;
  monitors: MonitorInfo[];
  media: MediaState;
  hardware: HardwareStats;
  shelf: ShelfItem[];
  clipboard: ClipboardItem[];
  notes: NoteItem[];
  windowContext: WindowContext;
}

export type IslandTab = 'media' | 'monitor' | 'shelf' | 'tools';

export interface PomodoroState {
  running: boolean;
  totalSeconds: number;
  remainingSeconds: number;
  label: string;
}

export const DEFAULT_CONFIG: AppConfig = {
  theme: 'pearl',
  opacity: 0.94,
  cornerRadius: 24,
  scale: 1.0,
  topOffset: 8,
  offsetX: 0,
  offsetY: 0,
  lockPosition: false,
  idleMetric: 'net',
  triggerMode: 'hover',
  hoverDelayMs: 200,
  scrollVolume: true,
  hideOnFullscreen: true,
  avoidMaximized: true,
  monitorMode: 'primary',
  monitorDeviceName: '',
  hotkey: 'Alt+Space',
  autostart: false,
  enableMedia: true,
  enableSpectrum: true,
  enableSystemHud: true,
  enableHardware: true,
  enableAdminSensors: false,
  enableShelf: true,
  clearTempShelfOnExit: true,
  enableClipboard: true,
  enablePomodoro: true,
  enableNotes: true,
  clearClipboardOnExit: false,
  clipboardPaused: false,
  language: 'zh-CN',
};

export function formatSpeed(bps: number): string {
  if (!Number.isFinite(bps) || bps < 1024) return `${Math.max(0, Math.round(bps))} B/s`;
  const kb = bps / 1024;
  if (kb < 1024) return `${kb < 10 ? kb.toFixed(1) : Math.round(kb)} KB/s`;
  const mb = kb / 1024;
  return `${mb.toFixed(mb < 10 ? 1 : 0)} MB/s`;
}

export function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  const kb = bytes / 1024;
  if (kb < 1024) return `${kb.toFixed(1)} KB`;
  const mb = kb / 1024;
  if (mb < 1024) return `${mb.toFixed(1)} MB`;
  return `${(mb / 1024).toFixed(2)} GB`;
}

export function formatTimeSec(sec: number): string {
  if (!Number.isFinite(sec) || sec < 0) return '0:00';
  const total = Math.floor(sec);
  const m = Math.floor(total / 60);
  const s = total % 60;
  return `${m}:${s.toString().padStart(2, '0')}`;
}
