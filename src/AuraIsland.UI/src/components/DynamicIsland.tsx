import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import {
  Activity,
  ClipboardPaste,
  Disc3,
  FolderKanban,
  Move,
  Palette,
  Pin,
  PinOff,
  RotateCcw,
  Settings,
  Sparkles,
  Square,
  VolumeX,
} from 'lucide-react';
import {
  AppConfig,
  ClipboardItem,
  DEFAULT_CONFIG,
  FullStateSnapshot,
  HardwareStats,
  HudEvent,
  IslandTab,
  MediaState,
  MediaTimelineUpdate,
  NoteItem,
  PomodoroState,
  ShelfItem,
  WindowContext,
} from '../types/ipc';
import { HostMessage, postFilesToHost, postToHost, useHostEvents } from '../hooks/useHostBridge';
import { emitSpectrum } from '../hooks/useSpectrumStore';
import { CompactPill } from './CompactPill';
import { HudToastView } from './HudToastView';
import { MediaPanel } from './MediaPanel';
import { MonitorPanel } from './MonitorPanel';
import { ShelfPanel } from './ShelfPanel';
import { ToolsPanel } from './ToolsPanel';

const INITIAL_MEDIA: MediaState = {
  hasMedia: false,
  isPlaying: false,
  title: '',
  artist: '',
  album: '',
  sourceApp: '',
  accentColor: '#60a5fa',
  positionSec: 0,
  durationSec: 0,
  canSkipNext: true,
  canSkipPrev: true,
};

const INITIAL_HARDWARE: HardwareStats = {
  cpuUsage: 0,
  ramUsedGb: 0,
  ramTotalGb: 0,
  ramUsage: 0,
  gpuName: '',
  netDownBps: 0,
  netUpBps: 0,
  isAdminSensorActive: false,
  isElevated: false,
};

const INITIAL_CONTEXT: WindowContext = {
  isFullscreen: false,
  isMaximized: false,
  isLightSystemTheme: false,
  dragNearTop: false,
};

export function DynamicIsland() {
  const [config, setConfig] = useState<AppConfig>(DEFAULT_CONFIG);
  const [media, setMedia] = useState<MediaState>(INITIAL_MEDIA);
  const [hardware, setHardware] = useState<HardwareStats>(INITIAL_HARDWARE);
  const [shelf, setShelf] = useState<ShelfItem[]>([]);
  const [clipboard, setClipboard] = useState<ClipboardItem[]>([]);
  const [notes, setNotes] = useState<NoteItem[]>([]);
  const [windowCtx, setWindowCtx] = useState<WindowContext>(INITIAL_CONTEXT);

  const [expanded, setExpanded] = useState(false);
  const [pinned, setPinned] = useState(false);
  const pinnedRef = useRef(false);
  pinnedRef.current = pinned;
  const [quickMenu, setQuickMenu] = useState(false);
  const [activeTab, setActiveTab] = useState<IslandTab>('media');
  const [activeHud, setActiveHud] = useState<HudEvent | null>(null);
  const [dragHovering, setDragHovering] = useState(false);
  const [inputFocused, setInputFocused] = useState(false);
  const [pomodoro, setPomodoro] = useState<PomodoroState>({
    running: false,
    totalSeconds: 25 * 60,
    remainingSeconds: 25 * 60,
    label: '专注 25m',
  });

  const pillRef = useRef<HTMLDivElement | null>(null);
  const hoverOpenTimer = useRef<number | null>(null);
  const hoverCloseTimer = useRef<number | null>(null);
  const hudTimer = useRef<number | null>(null);
  const dragWatchdogTimer = useRef<number | null>(null);
  const lastBoundsKey = useRef<string>('');
  const windowDragCandidate = useRef<{ x: number; y: number } | null>(null);
  const isDraggingWindowRef = useRef(false);
  const suppressNextClickRef = useRef(false);
  const prevPomodoroRemainingRef = useRef(pomodoro.remainingSeconds);

  // Sync Pomodoro countdown globally even while collapsed (pure state updater)
  useEffect(() => {
    if (!pomodoro.running) return;
    const id = window.setInterval(() => {
      setPomodoro((prev) => {
        if (!prev.running) return prev;
        if (prev.remainingSeconds <= 1) {
          return { ...prev, running: false, remainingSeconds: 0 };
        }
        return { ...prev, remainingSeconds: prev.remainingSeconds - 1 };
      });
    }, 1000);
    return () => window.clearInterval(id);
  }, [pomodoro.running]);

  // Run Pomodoro completion side effects outside the state updater
  useEffect(() => {
    const prevRem = prevPomodoroRemainingRef.current;
    prevPomodoroRemainingRef.current = pomodoro.remainingSeconds;
    if (prevRem > 0 && pomodoro.remainingSeconds === 0 && !pomodoro.running) {
      postToHost('hud:notify', {
        kind: 'timer',
        title: `${pomodoro.label} 已完成`,
        subtitle: '休息一下喝口水吧',
        accent: '#fb7185',
        durationMs: 3600,
      });
      playGentleChime();
    }
  }, [pomodoro.remainingSeconds, pomodoro.running, pomodoro.label]);

  useEffect(() => {
    return () => {
      if (hoverOpenTimer.current) window.clearTimeout(hoverOpenTimer.current);
      if (hoverCloseTimer.current) window.clearTimeout(hoverCloseTimer.current);
      if (hudTimer.current) window.clearTimeout(hudTimer.current);
      if (dragWatchdogTimer.current) window.clearTimeout(dragWatchdogTimer.current);
    };
  }, []);

  const clearTimers = () => {
    if (hoverOpenTimer.current) {
      window.clearTimeout(hoverOpenTimer.current);
      hoverOpenTimer.current = null;
    }
    if (hoverCloseTimer.current) {
      window.clearTimeout(hoverCloseTimer.current);
      hoverCloseTimer.current = null;
    }
  };

  const handleHostMessage = useCallback((msg: HostMessage) => {
    switch (msg.type) {
      case 'state:snapshot': {
        const snap = msg.payload as FullStateSnapshot;
        if (snap.config) setConfig(snap.config);
        if (snap.media) setMedia(snap.media);
        if (snap.hardware) setHardware(snap.hardware);
        if (snap.shelf) setShelf(snap.shelf);
        if (snap.clipboard) setClipboard(snap.clipboard);
        if (snap.notes) setNotes(snap.notes);
        if (snap.windowContext) setWindowCtx(snap.windowContext);
        break;
      }
      case 'config:update':
        setConfig(msg.payload as AppConfig);
        break;
      case 'media:update':
        setMedia(msg.payload as MediaState);
        break;
      case 'media:timeline': {
        const t = msg.payload as MediaTimelineUpdate;
        setMedia((prev) =>
          prev.hasMedia
            ? { ...prev, positionSec: t.positionSec, durationSec: t.durationSec, isPlaying: t.isPlaying }
            : prev
        );
        break;
      }
      case 'media:spectrum':
        emitSpectrum(msg.payload as number[]);
        break;
      case 'hardware:update':
        setHardware(msg.payload as HardwareStats);
        break;
      case 'shelf:update':
        setShelf(msg.payload as ShelfItem[]);
        break;
      case 'clipboard:update':
        setClipboard(msg.payload as ClipboardItem[]);
        break;
      case 'notes:update':
        setNotes(msg.payload as NoteItem[]);
        break;
      case 'window:context': {
        const ctx = msg.payload as WindowContext;
        setWindowCtx(ctx);
        if (ctx.isFullscreen) {
          setInputFocused(false);
          setDragHovering(false);
          setQuickMenu(false);
          setExpanded(false);
        }
        break;
      }
      case 'hud:event': {
        const hud = msg.payload as HudEvent;
        setActiveHud(hud);
        if (hudTimer.current) window.clearTimeout(hudTimer.current);
        hudTimer.current = window.setTimeout(() => {
          setActiveHud(null);
        }, Math.max(1000, hud.durationMs || 2000));
        break;
      }
      case 'shelf:dragHover': {
        const { hovering } = (msg.payload as { hovering: boolean }) || {};
        setDragHovering(Boolean(hovering));
        if (hovering) {
          setActiveTab('shelf');
          setExpanded(true);
        }
        break;
      }
      case 'shelf:dragOutEnd':
        setDragHovering(false);
        setExpanded(false);
        break;
      case 'window:dragEnd':
        isDraggingWindowRef.current = false;
        windowDragCandidate.current = null;
        window.setTimeout(() => {
          suppressNextClickRef.current = false;
        }, 120);
        break;
      case 'shelf:focusTab':
        setActiveTab('shelf');
        setExpanded(true);
        break;
      case 'host:blurCollapse':
        setInputFocused(false);
        setQuickMenu(false);
        if (!pinnedRef.current) setExpanded(false);
        break;
      case 'host:toggleExpand':
        setQuickMenu(false);
        setExpanded((prev) => {
          if (prev) {
            setInputFocused(false);
            setPinned(false);
          }
          return !prev;
        });
        break;
    }
  }, []);

  useHostEvents(handleHostMessage);

  useEffect(() => {
    postToHost('ui:ready');
  }, []);

  const hidden = config.hideOnFullscreen && windowCtx.isFullscreen;
  const slimMode = !expanded && !quickMenu && !activeHud && config.avoidMaximized && windowCtx.isMaximized;
  const showHud = !expanded && !quickMenu && Boolean(activeHud) && config.enableSystemHud;
  const isCustomPositioned = (config.offsetX ?? 0) !== 0 || (config.offsetY ?? 0) !== 0;

  // Compute dynamic dimensions for fluid Framer Motion spring morphing
  const targetDimensions = useMemo(() => {
    if (expanded) {
      return { width: 472, height: 248, radius: Math.max(22, config.cornerRadius) };
    }
    if (quickMenu) {
      const extraCount = (pomodoro.running ? 1 : 0) + (isCustomPositioned ? 1 : 0);
      return { width: 292 + extraCount * 74, height: 42, radius: 999 };
    }
    if (showHud) {
      return { width: 310, height: 48, radius: Math.min(26, config.cornerRadius) };
    }
    if (slimMode) {
      return { width: 112, height: 10, radius: 999 };
    }
    const isMediaCompact = config.enableMedia && media.hasMedia && media.isPlaying;
    if (isMediaCompact) {
      return { width: 252, height: 38, radius: 999 };
    }
    const idleW = config.idleMetric === 'none' || !config.enableHardware ? 118 : 196;
    return { width: idleW, height: 36, radius: 999 };
  }, [expanded, quickMenu, pomodoro.running, isCustomPositioned, showHud, slimMode, config.cornerRadius, config.enableMedia, config.idleMetric, config.enableHardware, media.hasMedia, media.isPlaying]);

  const targetRadiusRef = useRef(targetDimensions.radius);
  targetRadiusRef.current = targetDimensions.radius;

  // Report current pill bounding box to WPF for OS-native SetWindowRgn click-through (deduplicated)
  const reportBounds = useCallback(
    (force = false) => {
      const el = pillRef.current;
      if (!el) return;
      const r = el.getBoundingClientRect();
      const x = Math.round(r.left);
      const y = Math.round(r.top);
      const width = Math.round(r.width);
      const height = Math.round(r.height);
      if (width <= 10 || height <= 4) return;

      const radius = Math.round(Math.min(targetRadiusRef.current, Math.min(width, height) / 2));
      const focusFlag = expanded && inputFocused;
      const key = `${x}|${y}|${width}|${height}|${radius}|${focusFlag}`;
      if (!force && key === lastBoundsKey.current) return;
      lastBoundsKey.current = key;

      postToHost('ui:bounds', {
        x,
        y,
        width,
        height,
        radius,
        interactiveFocus: focusFlag,
      });
    },
    [expanded, inputFocused]
  );

  useEffect(() => {
    if (hidden) return;
    reportBounds(true);
    const el = pillRef.current;
    if (!el) return;
    const ro = new ResizeObserver(() => reportBounds(false));
    ro.observe(el);
    return () => ro.disconnect();
  }, [reportBounds, hidden, expanded, activeHud, windowCtx.isMaximized, config.scale, config.topOffset]);

  useEffect(() => {
    if (!expanded && inputFocused) {
      setInputFocused(false);
      postToHost('ui:releaseFocus');
    }
    postToHost('ui:activity', { expanded, activeTab, hidden, slimMode });
  }, [expanded, inputFocused, activeTab, hidden, slimMode]);

  const isLightTheme =
    config.theme === 'pearl' ||
    config.theme === 'glass' ||
    (config.theme === 'adaptive' && windowCtx.isLightSystemTheme);

  // Auto-stop Pomodoro if user disables it in Settings
  useEffect(() => {
    if (config.enablePomodoro === false && pomodoro.running) {
      setPomodoro((prev) => ({ ...prev, running: false, remainingSeconds: prev.totalSeconds }));
    }
  }, [config.enablePomodoro, pomodoro.running]);

  const hasTools =
    config.enablePomodoro !== false || config.enableClipboard !== false || config.enableNotes !== false;

  const availableTabs = useMemo(() => {
    const tabs: { id: IslandTab; label: string; icon: typeof Disc3 }[] = [];
    if (config.enableMedia) tabs.push({ id: 'media', label: '媒体', icon: Disc3 });
    if (config.enableHardware) tabs.push({ id: 'monitor', label: '监控', icon: Activity });
    if (config.enableShelf) tabs.push({ id: 'shelf', label: '暂存架', icon: FolderKanban });
    if (hasTools) tabs.push({ id: 'tools', label: '效率', icon: Sparkles });
    return tabs;
  }, [config.enableMedia, config.enableHardware, config.enableShelf, hasTools]);

  useEffect(() => {
    if (!availableTabs.some((t) => t.id === activeTab) && availableTabs.length > 0) {
      setActiveTab(availableTabs[0].id);
    }
  }, [availableTabs, activeTab]);

  const pillSurfaceStyle = useMemo(() => {
    const op = Math.max(0.55, Math.min(1, config.opacity));
    const effectiveTheme =
      config.theme === 'adaptive'
        ? windowCtx.isLightSystemTheme
          ? 'pearl'
          : 'aurora'
        : config.theme;

    if (effectiveTheme === 'pearl') {
      return {
        background: `linear-gradient(155deg, rgba(255, 255, 255, ${Math.min(0.97, op + 0.03).toFixed(2)}) 0%, rgba(240, 245, 255, ${op.toFixed(2)}) 55%, rgba(246, 240, 255, ${op.toFixed(2)}) 100%)`,
        backdropFilter: 'blur(28px) saturate(180%)',
        border: '1px solid rgba(99, 102, 241, 0.22)',
        boxShadow: `0 10px 28px rgba(15, 23, 42, 0.14), inset 0 1px 0 rgba(255, 255, 255, 0.95)`,
      };
    }

    if (effectiveTheme === 'glass') {
      return {
        background: `linear-gradient(145deg, rgba(235, 244, 255, ${(op * 0.88).toFixed(2)}) 0%, rgba(224, 236, 255, ${(op * 0.84).toFixed(2)}) 50%, rgba(237, 233, 254, ${(op * 0.86).toFixed(2)}) 100%)`,
        backdropFilter: 'blur(30px) saturate(210%)',
        border: '1px solid rgba(255, 255, 255, 0.78)',
        boxShadow: `0 12px 30px rgba(30, 58, 138, 0.15), inset 0 1px 0 rgba(255, 255, 255, 0.92)`,
      };
    }

    if (effectiveTheme === 'aurora') {
      return {
        background: `linear-gradient(140deg, rgba(44, 58, 96, ${op.toFixed(2)}) 0%, rgba(36, 48, 82, ${op.toFixed(2)}) 52%, rgba(62, 46, 94, ${op.toFixed(2)}) 100%)`,
        backdropFilter: 'blur(26px) saturate(185%)',
        border: `1px solid rgba(165, 196, 255, 0.28)`,
        boxShadow: `0 14px 34px rgba(15, 23, 42, 0.36), inset 0 1px 0 rgba(255, 255, 255, 0.24)`,
      };
    }

    // Sleek OLED Obsidian (for users who explicitly want pure dark)
    return {
      background: `linear-gradient(180deg, rgba(22, 26, 38, ${op.toFixed(2)}) 0%, rgba(12, 14, 22, ${op.toFixed(2)}) 100%)`,
      backdropFilter: 'blur(20px)',
      border: '1px solid rgba(255, 255, 255, 0.14)',
      boxShadow: `0 14px 36px rgba(0, 0, 0, 0.55), inset 0 1px 0 rgba(255, 255, 255, 0.12)`,
    };
  }, [config.theme, config.opacity, windowCtx.isLightSystemTheme]);

  const handleMouseEnter = () => {
    clearTimers();
    if (expanded || quickMenu) return;
    if (config.triggerMode === 'hover') {
      hoverOpenTimer.current = window.setTimeout(() => {
        if (media.hasMedia && media.isPlaying && config.enableMedia) {
          setActiveTab('media');
        } else if (pomodoro.running && config.enablePomodoro !== false) {
          setActiveTab('tools');
        }
        setExpanded(true);
      }, Math.max(40, config.hoverDelayMs));
    }
  };

  const handleMouseLeave = () => {
    clearTimers();
    if (isDraggingWindowRef.current) return;
    if (quickMenu) {
      hoverCloseTimer.current = window.setTimeout(() => setQuickMenu(false), 240);
      return;
    }
    if (!expanded || pinned || inputFocused || dragHovering) return;
    hoverCloseTimer.current = window.setTimeout(() => {
      setExpanded(false);
    }, 280);
  };

  const handlePillClick = () => {
    if (suppressNextClickRef.current) {
      suppressNextClickRef.current = false;
      return;
    }
    if (quickMenu) return;
    if (!expanded) {
      clearTimers();
      if (pomodoro.running && !(media.hasMedia && media.isPlaying) && config.enablePomodoro !== false) {
        setActiveTab('tools');
      }
      setExpanded(true);
    }
  };

  const handlePillMouseDown = (e: React.MouseEvent) => {
    // Middle-click on compact pill directly toggles play/pause
    if (!expanded && e.button === 1) {
      e.preventDefault();
      clearTimers();
      postToHost('media:toggle');
      return;
    }

    // Left-button drag candidate on compact pill or expanded header bar
    if (e.button === 0 && !config.lockPosition && !quickMenu) {
      const target = e.target as HTMLElement;
      const onInteractive = Boolean(target.closest('button, input, textarea, a, [data-no-window-drag="true"]'));
      const onDragZone = !expanded || Boolean(target.closest('[data-window-drag-handle="true"]'));
      if (!onInteractive && onDragZone) {
        windowDragCandidate.current = { x: e.clientX, y: e.clientY };
      }
    }
  };

  const handlePillMouseMove = (e: React.MouseEvent) => {
    const start = windowDragCandidate.current;
    if (!start || isDraggingWindowRef.current) return;
    if ((e.buttons & 1) === 0) {
      windowDragCandidate.current = null;
      return;
    }
    const dx = e.clientX - start.x;
    const dy = e.clientY - start.y;
    if (dx * dx + dy * dy > 25) {
      windowDragCandidate.current = null;
      isDraggingWindowRef.current = true;
      suppressNextClickRef.current = true;
      clearTimers();
      postToHost('window:startDrag');
    }
  };

  const handlePillMouseUp = () => {
    windowDragCandidate.current = null;
  };

  const handlePillContextMenu = (e: React.MouseEvent) => {
    e.preventDefault();
    if (!expanded) {
      clearTimers();
      setQuickMenu((prev) => !prev);
    }
  };

  const handleWheel = (e: React.WheelEvent) => {
    if (!expanded && config.scrollVolume) {
      e.preventDefault();
      const step = e.deltaY < 0 ? 0.04 : -0.04;
      postToHost('volume:delta', { delta: step });
    }
  };

  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape' && (expanded || quickMenu)) {
        setInputFocused(false);
        setPinned(false);
        setQuickMenu(false);
        setExpanded(false);
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [expanded, quickMenu]);

  const handleDragOver = (e: React.DragEvent) => {
    if (!config.enableShelf) return;
    e.preventDefault();
    e.dataTransfer.dropEffect = 'copy';
    setDragHovering(true);
    setActiveTab('shelf');
    setExpanded(true);

    // Safety watchdog: if user drags away or hits Esc without firing dragleave, auto-reset dragHovering
    if (dragWatchdogTimer.current) window.clearTimeout(dragWatchdogTimer.current);
    dragWatchdogTimer.current = window.setTimeout(() => {
      setDragHovering(false);
    }, 450);
  };

  const handleDragLeave = (e: React.DragEvent) => {
    if (e.currentTarget.contains(e.relatedTarget as Node)) return;
    if (dragWatchdogTimer.current) {
      window.clearTimeout(dragWatchdogTimer.current);
      dragWatchdogTimer.current = null;
    }
    setDragHovering(false);
  };

  const handleDrop = (e: React.DragEvent) => {
    e.preventDefault();
    if (dragWatchdogTimer.current) {
      window.clearTimeout(dragWatchdogTimer.current);
      dragWatchdogTimer.current = null;
    }
    setDragHovering(false);
    if (!config.enableShelf) return;

    const files = Array.from(e.dataTransfer.files || []);
    if (files.length > 0) {
      postFilesToHost(files);
      setActiveTab('shelf');
      setExpanded(true);
      return;
    }

    const text = e.dataTransfer.getData('text/plain');
    if (text && text.trim()) {
      postToHost('shelf:addText', { text });
      setActiveTab('shelf');
      setExpanded(true);
    }
  };

  return (
    <div
      className="flex h-full w-full items-start justify-center"
      style={{ paddingTop: `${Math.max(2, slimMode ? 3 : config.topOffset)}px` }}
      onDragOver={handleDragOver}
      onDragLeave={handleDragLeave}
      onDrop={handleDrop}
    >
      <AnimatePresence>
        {!hidden && (
          <motion.div
            ref={pillRef}
            onMouseEnter={handleMouseEnter}
            onMouseLeave={handleMouseLeave}
            onClick={handlePillClick}
            onMouseDown={handlePillMouseDown}
            onMouseMove={handlePillMouseMove}
            onMouseUp={handlePillMouseUp}
            onContextMenu={handlePillContextMenu}
            onWheel={handleWheel}
            onUpdate={() => reportBounds(false)}
            onAnimationComplete={() => reportBounds(true)}
            initial={{ opacity: 0, y: -18, scale: 0.9 }}
            animate={{
              opacity: 1,
              y: 0,
              width: targetDimensions.width,
              height: targetDimensions.height,
              borderRadius: targetDimensions.radius,
              scale: config.scale,
            }}
            exit={{ opacity: 0, y: -24, scale: 0.88 }}
            transition={{
              type: 'spring',
              stiffness: 430,
              damping: 33,
              mass: 0.82,
            }}
            style={{
              ...pillSurfaceStyle,
              transformOrigin: 'top center',
            }}
            className="relative overflow-hidden"
          >
            <AnimatePresence mode="wait">
              {expanded ? (
                <motion.div
                  key="expanded"
                  initial={{ opacity: 0, y: -4 }}
                  animate={{ opacity: 1, y: 0 }}
                  exit={{ opacity: 0, y: -4 }}
                  transition={{ duration: 0.14 }}
                  className="flex h-full w-full flex-col px-4 pt-3 pb-3.5"
                >
                  {/* Top Tab Bar + Drag Handle + Pin + Settings Gear */}
                  <div
                    data-window-drag-handle="true"
                    className={`mb-2.5 flex items-center justify-between ${config.lockPosition ? '' : 'cursor-grab active:cursor-grabbing'}`}
                    title={config.lockPosition ? undefined : '按住顶栏空白处可拖动移动云檐位置'}
                  >
                    <div
                      className={`flex items-center gap-1 rounded-full p-0.5 ${
                        isLightTheme ? 'bg-indigo-950/[0.06] ring-1 ring-indigo-950/[0.05]' : 'bg-white/[0.08]'
                      }`}
                    >
                      {availableTabs.map(({ id, label, icon: Icon }) => {
                        const active = activeTab === id;
                        return (
                          <button
                            key={id}
                            onClick={(e) => {
                              e.stopPropagation();
                              setActiveTab(id);
                            }}
                            className={`relative flex items-center gap-1 rounded-full px-2.5 py-1 text-[11px] font-medium transition ${
                              active
                                ? isLightTheme
                                  ? 'bg-gradient-to-r from-sky-500 to-indigo-500 text-white shadow-sm shadow-sky-500/25'
                                  : 'bg-gradient-to-r from-sky-400/30 to-violet-400/30 text-white ring-1 ring-white/25 shadow-sm'
                                : isLightTheme
                                  ? 'text-slate-600 hover:text-slate-900'
                                  : 'text-white/70 hover:text-white'
                            }`}
                          >
                            <Icon className="h-3 w-3" />
                            {label}
                            {id === 'shelf' && shelf.length > 0 && (
                              <span
                                className={`ml-0.5 rounded-full px-1 text-[9px] ${
                                  active
                                    ? 'bg-white/25 text-white'
                                    : isLightTheme
                                      ? 'bg-sky-500/15 text-sky-700'
                                      : 'bg-sky-400/25 text-sky-200'
                                }`}
                              >
                                {shelf.length}
                              </span>
                            )}
                          </button>
                        );
                      })}
                    </div>

                    <div className="flex items-center gap-1">
                      {!config.lockPosition && (
                        <span
                          data-window-drag-handle="true"
                          className={`flex h-7 w-6 cursor-grab items-center justify-center rounded-full active:cursor-grabbing ${
                            isLightTheme ? 'text-slate-400 hover:text-slate-600' : 'text-white/40 hover:text-white/75'
                          }`}
                          title="按住拖动位置（或在紧凑态直接拖动）"
                        >
                          <Move className="h-3 w-3" />
                        </span>
                      )}
                      <button
                        onClick={(e) => {
                          e.stopPropagation();
                          setPinned((prev) => !prev);
                        }}
                        className={`flex h-7 w-7 items-center justify-center rounded-full transition ${
                          pinned
                            ? 'bg-sky-500/25 text-sky-400'
                            : isLightTheme
                              ? 'text-slate-500 hover:bg-slate-900/10 hover:text-slate-900'
                              : 'text-white/55 hover:bg-white/10 hover:text-white'
                        }`}
                        title={pinned ? '取消固定（移出鼠标自动收起）' : '固定展开面板'}
                      >
                        {pinned ? <PinOff className="h-3.5 w-3.5" /> : <Pin className="h-3.5 w-3.5" />}
                      </button>

                      <button
                        onClick={(e) => {
                          e.stopPropagation();
                          postToHost('app:openSettings');
                        }}
                        className={`flex h-7 w-7 items-center justify-center rounded-full transition ${
                          isLightTheme
                            ? 'text-slate-500 hover:bg-slate-900/10 hover:text-slate-900'
                            : 'text-white/55 hover:bg-white/10 hover:text-white'
                        }`}
                        title="打开设置中心"
                      >
                        <Settings className="h-3.5 w-3.5" />
                      </button>
                    </div>
                  </div>

                  {/* Active Panel Body */}
                  <div className="flex-1 overflow-hidden">
                    {availableTabs.length === 0 ? (
                      <div className="flex h-[182px] flex-col items-center justify-center gap-2.5 text-center">
                        <div className={`text-[13px] font-medium ${isLightTheme ? 'text-slate-800' : 'text-white/90'}`}>
                          所有功能模块均已关闭
                        </div>
                        <div className={`text-[11px] ${isLightTheme ? 'text-slate-500' : 'text-white/55'}`}>
                          可在设置中心重新启用媒体、监控、暂存架或效率工具
                        </div>
                        <button
                          onClick={(e) => {
                            e.stopPropagation();
                            postToHost('app:openSettings');
                          }}
                          className="rounded-full bg-sky-500/20 px-3.5 py-1.5 text-[11.5px] font-semibold text-sky-400 transition hover:bg-sky-500/30"
                        >
                          打开设置中心
                        </button>
                      </div>
                    ) : (
                      <>
                        {activeTab === 'media' && config.enableMedia && (
                          <MediaPanel config={config} media={media} isLight={isLightTheme} />
                        )}
                        {activeTab === 'monitor' && config.enableHardware && (
                          <MonitorPanel hardware={hardware} isLight={isLightTheme} />
                        )}
                        {activeTab === 'shelf' && config.enableShelf && (
                          <ShelfPanel items={shelf} dragHovering={dragHovering} isLight={isLightTheme} />
                        )}
                        {activeTab === 'tools' && hasTools && (
                          <ToolsPanel
                            config={config}
                            pomodoro={pomodoro}
                            onPomodoroChange={setPomodoro}
                            clipboard={clipboard}
                            notes={notes}
                            isLight={isLightTheme}
                            onInputFocusChange={(focused) => {
                              setInputFocused(focused);
                              postToHost(focused ? 'ui:requestFocus' : 'ui:releaseFocus');
                            }}
                          />
                        )}
                      </>
                    )}
                  </div>
                </motion.div>
              ) : quickMenu ? (
                <motion.div
                  key="quick-menu"
                  initial={{ opacity: 0, scale: 0.94 }}
                  animate={{ opacity: 1, scale: 1 }}
                  exit={{ opacity: 0, scale: 0.94 }}
                  transition={{ duration: 0.14 }}
                  className="flex h-full w-full items-center justify-around px-2.5"
                >
                  {[
                    ...(pomodoro.running
                      ? [
                          {
                            label: '停番茄钟',
                            icon: Square,
                            action: () =>
                              setPomodoro((prev) => ({
                                ...prev,
                                running: false,
                                remainingSeconds: prev.totalSeconds,
                              })),
                          },
                        ]
                      : []),
                    ...(isCustomPositioned
                      ? [
                          {
                            label: '回居中',
                            icon: RotateCcw,
                            action: () => postToHost('window:resetPosition'),
                          },
                        ]
                      : []),
                    {
                      label: '静音',
                      icon: VolumeX,
                      action: () => postToHost('volume:toggleMute'),
                    },
                    {
                      label: '粘贴暂存',
                      icon: ClipboardPaste,
                      action: () => postToHost('shelf:pasteClipboard'),
                    },
                    {
                      label: '切主题',
                      icon: Palette,
                      action: () => postToHost('config:cycleTheme'),
                    },
                    {
                      label: '设置',
                      icon: Settings,
                      action: () => postToHost('app:openSettings'),
                    },
                  ].map(({ label, icon: Icon, action }) => (
                    <button
                      key={label}
                      onClick={(e) => {
                        e.stopPropagation();
                        setQuickMenu(false);
                        action();
                      }}
                      className={`flex items-center gap-1 rounded-full px-2 py-1 text-[11px] font-medium transition ${
                        isLightTheme
                          ? 'text-slate-700 hover:bg-slate-900/10'
                          : 'text-white/85 hover:bg-white/12'
                      }`}
                    >
                      <Icon className="h-3.5 w-3.5 text-sky-400" />
                      {label}
                    </button>
                  ))}
                </motion.div>
              ) : showHud && activeHud ? (
                <motion.div key={`hud-${activeHud.kind}`} className="h-full w-full">
                  <HudToastView hud={activeHud} isLight={isLightTheme} />
                </motion.div>
              ) : (
                <motion.div
                  key={slimMode ? 'slim' : 'compact'}
                  initial={{ opacity: 0 }}
                  animate={{ opacity: 1 }}
                  exit={{ opacity: 0 }}
                  transition={{ duration: 0.14 }}
                  className="h-full w-full cursor-pointer"
                >
                  <CompactPill
                    config={config}
                    media={media}
                    hardware={hardware}
                    pomodoro={pomodoro}
                    isLight={isLightTheme}
                    slimMode={slimMode}
                  />
                </motion.div>
              )}
            </AnimatePresence>
          </motion.div>
        )}
      </AnimatePresence>
    </div>
  );
}

function playGentleChime() {
  try {
    const AudioCtx = window.AudioContext || (window as unknown as { webkitAudioContext: typeof AudioContext }).webkitAudioContext;
    const ctx = new AudioCtx();
    const osc = ctx.createOscillator();
    const gain = ctx.createGain();
    osc.type = 'sine';
    osc.frequency.setValueAtTime(660, ctx.currentTime);
    osc.frequency.exponentialRampToValueAtTime(880, ctx.currentTime + 0.18);
    gain.gain.setValueAtTime(0.08, ctx.currentTime);
    gain.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + 0.5);
    osc.connect(gain);
    gain.connect(ctx.destination);
    osc.onended = () => {
      ctx.close().catch(() => {});
    };
    osc.start();
    osc.stop(ctx.currentTime + 0.52);
  } catch {
    // Ignore if audio context is unavailable
  }
}
