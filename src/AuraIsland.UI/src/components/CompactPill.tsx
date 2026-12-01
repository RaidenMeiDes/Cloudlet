import { useEffect, useState } from 'react';
import { motion } from 'framer-motion';
import { ArrowDown, Cpu, Disc3, MemoryStick, Timer } from 'lucide-react';
import { AppConfig, HardwareStats, MediaState, PomodoroState, formatSpeed, formatTimeSec } from '../types/ipc';

interface CompactPillProps {
  config: AppConfig;
  media: MediaState;
  spectrum: number[];
  hardware: HardwareStats;
  pomodoro: PomodoroState;
  isLight: boolean;
  slimMode: boolean;
}

export function CompactPill({
  config,
  media,
  spectrum,
  hardware,
  pomodoro,
  isLight,
  slimMode,
}: CompactPillProps) {
  const [nowStr, setNowStr] = useState(() => formatClock());

  useEffect(() => {
    const id = setInterval(() => setNowStr(formatClock()), 1000);
    return () => clearInterval(id);
  }, []);

  if (slimMode) {
    return (
      <div className="flex h-full w-full items-center justify-center px-3">
        <div
          className="h-[3px] w-14 rounded-full transition-all"
          style={{
            background:
              media.hasMedia && media.isPlaying
                ? `linear-gradient(90deg, transparent, ${media.accentColor}, transparent)`
                : isLight
                  ? 'rgba(15, 23, 42, 0.35)'
                  : 'rgba(255, 255, 255, 0.4)',
          }}
        />
      </div>
    );
  }

  const showMediaCompact = config.enableMedia && media.hasMedia && media.isPlaying;
  const miniBars = pickMiniSpectrum(spectrum, 5);
  const subTextClass = isLight ? 'text-slate-600' : 'text-white/60';
  const mainTextClass = isLight ? 'text-slate-900' : 'text-white/95';

  // Priority 1: Active Playing Media
  if (showMediaCompact) {
    return (
      <div className="flex h-full w-full items-center justify-between gap-2.5 px-2.5">
        <div className="flex min-w-0 items-center gap-2">
          <div className="relative h-6 w-6 shrink-0 overflow-hidden rounded-full ring-1 ring-white/20">
            {media.thumbnailBase64 ? (
              <img
                src={media.thumbnailBase64}
                alt=""
                className="h-full w-full object-cover"
              />
            ) : (
              <div
                className="flex h-full w-full items-center justify-center"
                style={{ backgroundColor: `${media.accentColor}33` }}
              >
                <Disc3 className="h-3.5 w-3.5 animate-spin" style={{ color: media.accentColor, animationDuration: '5s' }} />
              </div>
            )}
          </div>
          <span className={`max-w-[104px] truncate text-[12px] font-medium tracking-tight ${mainTextClass}`}>
            {media.title || media.sourceApp}
          </span>
        </div>

        <div className="flex items-center gap-2">
          {pomodoro.running && (
            <span className="flex items-center gap-1 rounded-full bg-rose-500/20 px-1.5 py-0.5 text-[10px] font-semibold tabular-nums text-rose-300">
              <Timer className="h-2.5 w-2.5" />
              {formatTimeSec(pomodoro.remainingSeconds)}
            </span>
          )}
          <div className="flex h-4 items-end gap-[2.5px] pr-0.5">
            {miniBars.map((val, idx) => (
              <motion.span
                key={idx}
                className="w-[2.5px] rounded-full"
                animate={{
                  height: config.enableSpectrum ? Math.max(3, Math.round(val * 15)) : 4 + ((idx * 3) % 8),
                }}
                transition={{ duration: 0.08 }}
                style={{ backgroundColor: media.accentColor }}
              />
            ))}
          </div>
        </div>
      </div>
    );
  }

  // Priority 2: Running Pomodoro Timer in Idle
  if (pomodoro.running) {
    return (
      <div className="flex h-full w-full items-center justify-between gap-3 px-3.5">
        <div className="flex items-center gap-1.5">
          <span className="h-2 w-2 animate-pulse rounded-full bg-rose-400" />
          <span className={`text-[12px] font-medium ${mainTextClass}`}>{pomodoro.label}</span>
        </div>
        <span className="font-mono text-[12px] font-semibold tabular-nums text-rose-400">
          {formatTimeSec(pomodoro.remainingSeconds)}
        </span>
      </div>
    );
  }

  // Priority 3: Smart Adaptive Idle Pill (Clock + optional 1 micro-metric)
  return (
    <div className="flex h-full w-full items-center justify-between gap-3 px-3.5">
      <div className="flex items-center gap-2">
        <span
          className="h-1.5 w-1.5 rounded-full"
          style={{
            backgroundColor: '#60a5fa',
            boxShadow: '0 0 8px rgba(96, 165, 250, 0.85)',
          }}
        />
        <span className={`font-mono text-[12.5px] font-semibold tracking-tight tabular-nums ${mainTextClass}`}>
          {nowStr}
        </span>
      </div>

      {config.idleMetric !== 'none' && config.enableHardware && (
        <div className={`flex items-center gap-1 text-[11px] font-medium tabular-nums ${subTextClass}`}>
          {config.idleMetric === 'net' && (
            <>
              <ArrowDown className="h-3 w-3 text-sky-400" />
              <span>{formatSpeed(hardware.netDownBps)}</span>
            </>
          )}
          {config.idleMetric === 'cpu' && (
            <>
              <Cpu className="h-3 w-3 text-violet-400" />
              <span>{Math.round(hardware.cpuUsage)}%</span>
            </>
          )}
          {config.idleMetric === 'ram' && (
            <>
              <MemoryStick className="h-3 w-3 text-emerald-400" />
              <span>{Math.round(hardware.ramUsage)}%</span>
            </>
          )}
        </div>
      )}
    </div>
  );
}

function formatClock(): string {
  const d = new Date();
  const hh = d.getHours().toString().padStart(2, '0');
  const mm = d.getMinutes().toString().padStart(2, '0');
  return `${hh}:${mm}`;
}

function pickMiniSpectrum(bands: number[], count: number): number[] {
  if (!bands || bands.length === 0) return [0.22, 0.45, 0.72, 0.38, 0.25];
  const result: number[] = [];
  const step = Math.max(1, Math.floor(bands.length / count));
  for (let i = 0; i < count; i++) {
    const v = bands[Math.min(bands.length - 1, i * step + 1)] ?? 0;
    result.push(Math.max(0.14, v));
  }
  return result;
}
