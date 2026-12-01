import { motion } from 'framer-motion';
import {
  BatteryCharging,
  Bluetooth,
  Keyboard,
  Languages,
  Sparkles,
  Sun,
  Timer,
  Volume2,
  VolumeX,
} from 'lucide-react';
import { HudEvent } from '../types/ipc';

interface HudToastViewProps {
  hud: HudEvent;
  isLight: boolean;
}

export function HudToastView({ hud, isLight }: HudToastViewProps) {
  const accent = hud.accent || '#60a5fa';
  const textMain = isLight ? 'text-slate-900' : 'text-white';
  const textSub = isLight ? 'text-slate-500' : 'text-white/60';

  const renderIcon = () => {
    const cls = 'h-4 w-4';
    switch (hud.kind) {
      case 'volume':
        return hud.muted ? <VolumeX className={cls} style={{ color: accent }} /> : <Volume2 className={cls} style={{ color: accent }} />;
      case 'brightness':
        return <Sun className={cls} style={{ color: accent }} />;
      case 'bluetooth':
        return <Bluetooth className={cls} style={{ color: accent }} />;
      case 'caps':
        return <Keyboard className={cls} style={{ color: accent }} />;
      case 'ime':
        return <Languages className={cls} style={{ color: accent }} />;
      case 'power':
        return <BatteryCharging className={cls} style={{ color: accent }} />;
      case 'timer':
        return <Timer className={cls} style={{ color: accent }} />;
      default:
        return <Sparkles className={cls} style={{ color: accent }} />;
    }
  };

  const hasBar = typeof hud.value === 'number' && (hud.kind === 'volume' || hud.kind === 'brightness');

  return (
    <motion.div
      initial={{ opacity: 0, scale: 0.94 }}
      animate={{ opacity: 1, scale: 1 }}
      exit={{ opacity: 0, scale: 0.94 }}
      transition={{ duration: 0.16 }}
      className="flex h-full w-full items-center justify-between gap-3 px-4"
    >
      <div className="flex min-w-0 items-center gap-2.5">
        <div
          className="flex h-7 w-7 shrink-0 items-center justify-center rounded-full"
          style={{ backgroundColor: `${accent}24` }}
        >
          {renderIcon()}
        </div>
        <div className="min-w-0">
          <div className={`truncate text-[12.5px] font-semibold leading-tight ${textMain}`}>{hud.title}</div>
          {hud.subtitle && <div className={`truncate text-[10.5px] leading-tight ${textSub}`}>{hud.subtitle}</div>}
        </div>
      </div>

      {hasBar ? (
        <div className="flex items-center gap-2">
          <div className={`h-1.5 w-20 overflow-hidden rounded-full ${isLight ? 'bg-slate-900/12' : 'bg-white/15'}`}>
            <motion.div
              className="h-full rounded-full"
              animate={{ width: `${Math.max(0, Math.min(100, hud.value ?? 0))}%` }}
              transition={{ type: 'spring', stiffness: 420, damping: 32 }}
              style={{ backgroundColor: accent }}
            />
          </div>
          <span className={`w-7 text-right font-mono text-[11px] font-semibold tabular-nums ${textSub}`}>
            {Math.round(hud.value ?? 0)}%
          </span>
        </div>
      ) : typeof hud.value === 'number' ? (
        <span
          className="rounded-full px-2 py-0.5 font-mono text-[11px] font-semibold tabular-nums"
          style={{ backgroundColor: `${accent}24`, color: accent }}
        >
          {Math.round(hud.value)}%
        </span>
      ) : null}
    </motion.div>
  );
}
