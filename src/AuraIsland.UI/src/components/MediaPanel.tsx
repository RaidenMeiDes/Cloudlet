import { useRef, useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import { Disc3, Pause, Play, SkipBack, SkipForward } from 'lucide-react';
import { AppConfig, MediaState, formatTimeSec } from '../types/ipc';
import { postToHost } from '../hooks/useHostBridge';

interface MediaPanelProps {
  config: AppConfig;
  media: MediaState;
  spectrum: number[];
  isLight: boolean;
}

export function MediaPanel({ config, media, spectrum, isLight }: MediaPanelProps) {
  const [scrubSec, setScrubSec] = useState<number | null>(null);
  const trackRef = useRef<HTMLDivElement | null>(null);
  const scrubbingRef = useRef(false);

  const accent = media.accentColor || '#60a5fa';
  const mainText = isLight ? 'text-slate-900' : 'text-white';
  const subText = isLight ? 'text-slate-500' : 'text-white/60';
  const btnHover = isLight ? 'hover:bg-slate-900/10' : 'hover:bg-white/10';
  const sessions = media.sessions ?? [];

  if (!media.hasMedia) {
    return (
      <div className="flex h-[182px] flex-col items-center justify-center gap-2 text-center">
        <div
          className="flex h-12 w-12 items-center justify-center rounded-2xl"
          style={{ background: isLight ? 'rgba(15,23,42,0.06)' : 'rgba(255,255,255,0.06)' }}
        >
          <Disc3 className={`h-6 w-6 ${subText}`} />
        </div>
        <div className={`text-[13px] font-medium ${mainText}`}>暂无正在播放的媒体</div>
        <div className={`text-[11px] ${subText}`}>
          打开网易云音乐、QQ音乐、Spotify 或浏览器视频后自动同步
        </div>
      </div>
    );
  }

  const displayPos = scrubSec ?? media.positionSec;
  const progress = media.durationSec > 0 ? Math.min(100, (displayPos / media.durationSec) * 100) : 0;
  const bars =
    spectrum.length >= 20
      ? spectrum.slice(0, 20)
      : Array.from({ length: 20 }, (_, i) => (media.isPlaying ? 0.12 + ((i * 7) % 10) * 0.03 : 0.06));

  const calcSecondsFromClientX = (clientX: number) => {
    const el = trackRef.current;
    if (!el || media.durationSec <= 0) return 0;
    const rect = el.getBoundingClientRect();
    const ratio = Math.max(0, Math.min(1, (clientX - rect.left) / rect.width));
    return ratio * media.durationSec;
  };

  const handleSeekPointerDown = (e: React.PointerEvent<HTMLDivElement>) => {
    if (media.durationSec <= 0) return;
    e.currentTarget.setPointerCapture(e.pointerId);
    scrubbingRef.current = true;
    setScrubSec(calcSecondsFromClientX(e.clientX));
  };

  const handleSeekPointerMove = (e: React.PointerEvent<HTMLDivElement>) => {
    if (!scrubbingRef.current) return;
    setScrubSec(calcSecondsFromClientX(e.clientX));
  };

  const handleSeekPointerUp = (e: React.PointerEvent<HTMLDivElement>) => {
    if (!scrubbingRef.current) return;
    scrubbingRef.current = false;
    const target = calcSecondsFromClientX(e.clientX);
    setScrubSec(null);
    postToHost('media:seek', { seconds: target });
  };

  const trackKey = `${media.title}|${media.artist}|${media.sourceApp}`;

  return (
    <div className="relative flex h-[182px] flex-col justify-between">
      {/* Subtle breathing album ambient glow */}
      <motion.div
        animate={{
          opacity: media.isPlaying ? [0.2, 0.34, 0.2] : 0.1,
          scale: media.isPlaying ? [1, 1.08, 1] : 0.92,
        }}
        transition={{ duration: 3.4, repeat: Infinity, ease: 'easeInOut' }}
        className="pointer-events-none absolute -top-6 -left-6 h-28 w-28 rounded-full blur-2xl"
        style={{ backgroundColor: accent }}
      />

      {/* Top row: iOS-style animated cover + Metadata + Multi-session switcher */}
      <div className="relative flex items-center gap-3.5">
        <motion.div
          animate={{
            scale: media.isPlaying ? 1 : 0.9,
            opacity: media.isPlaying ? 1 : 0.72,
          }}
          transition={{ type: 'spring', stiffness: 360, damping: 26 }}
          className="relative h-16 w-16 shrink-0 overflow-hidden rounded-2xl shadow-lg ring-1 ring-white/15"
          style={{
            boxShadow: media.isPlaying ? `0 8px 22px ${accent}38` : '0 4px 12px rgba(0,0,0,0.35)',
          }}
        >
          <AnimatePresence mode="wait">
            <motion.div
              key={trackKey}
              initial={{ opacity: 0, scale: 0.92 }}
              animate={{ opacity: 1, scale: 1 }}
              exit={{ opacity: 0, scale: 0.92 }}
              transition={{ duration: 0.2 }}
              className="h-full w-full"
            >
              {media.thumbnailBase64 ? (
                <img src={media.thumbnailBase64} alt="" className="h-full w-full object-cover" />
              ) : (
                <div
                  className="flex h-full w-full items-center justify-center"
                  style={{ background: `linear-gradient(135deg, ${accent}44, ${accent}18)` }}
                >
                  <Disc3
                    className={`h-7 w-7 ${media.isPlaying ? 'animate-spin' : ''}`}
                    style={{ color: accent, animationDuration: '6s' }}
                  />
                </div>
              )}
            </motion.div>
          </AnimatePresence>
        </motion.div>

        <div className="min-w-0 flex-1">
          <div className="mb-1 flex items-center justify-between gap-1.5">
            <div className="flex min-w-0 items-center gap-1.5">
              <span
                className="inline-flex shrink-0 items-center rounded-full px-2 py-0.5 text-[10px] font-medium"
                style={{ backgroundColor: `${accent}24`, color: accent }}
              >
                {media.sourceApp || '媒体播放'}
              </span>
              {media.isPlaying && (
                <span className="h-1.5 w-1.5 shrink-0 animate-pulse rounded-full" style={{ backgroundColor: accent }} />
              )}
            </div>

            {/* Multi-player quick switcher when >1 SMTC session exists */}
            {sessions.length > 1 && (
              <div className="flex shrink-0 items-center gap-1">
                {sessions.slice(0, 3).map((s) => (
                  <button
                    key={s.id}
                    onClick={() => postToHost('media:selectSession', { id: s.id })}
                    className={`max-w-[68px] truncate rounded-full px-1.5 py-0.5 text-[9.5px] font-medium transition ${
                      s.isActive
                        ? isLight
                          ? 'bg-slate-900 text-white'
                          : 'bg-white/20 text-white'
                        : isLight
                          ? 'bg-slate-900/8 text-slate-600 hover:bg-slate-900/15'
                          : 'bg-white/8 text-white/55 hover:bg-white/15 hover:text-white'
                    }`}
                    title={`${s.appName}${s.title ? ` · ${s.title}` : ''}`}
                  >
                    {s.appName}
                  </button>
                ))}
              </div>
            )}
          </div>

          <AnimatePresence mode="wait">
            <motion.div
              key={trackKey}
              initial={{ opacity: 0, y: 3 }}
              animate={{ opacity: 1, y: 0 }}
              exit={{ opacity: 0, y: -3 }}
              transition={{ duration: 0.16 }}
            >
              <div className={`truncate text-[14.5px] font-semibold tracking-tight ${mainText}`}>
                {media.title || '未知曲目'}
              </div>
              <div className={`truncate text-[12px] ${subText}`}>
                {media.artist || media.album || '未知艺术家'}
              </div>
            </motion.div>
          </AnimatePresence>
        </div>
      </div>

      {/* Middle: 20-band real-time WASAPI audio spectrum */}
      <div className="my-1.5 flex h-9 items-end justify-between gap-[3px] px-1">
        {bars.map((val, idx) => {
          const pct = config.enableSpectrum
            ? Math.max(8, Math.round(val * 100))
            : media.isPlaying
              ? 20 + ((idx * 17) % 45)
              : 10;
          return (
            <motion.div
              key={idx}
              className="flex-1 rounded-full"
              animate={{ height: `${pct}%` }}
              transition={{ duration: 0.08 }}
              style={{
                background: `linear-gradient(180deg, ${accent}, ${accent}44)`,
                opacity: media.isPlaying ? 0.92 : 0.32,
              }}
            />
          );
        })}
      </div>

      {/* Bottom: Scrubbable seek bar + Transport controls */}
      <div className="space-y-2">
        <div className="flex items-center gap-2">
          <span className={`w-8 font-mono text-[10px] tabular-nums ${subText}`}>
            {formatTimeSec(displayPos)}
          </span>
          <div
            ref={trackRef}
            onPointerDown={handleSeekPointerDown}
            onPointerMove={handleSeekPointerMove}
            onPointerUp={handleSeekPointerUp}
            onPointerCancel={() => {
              scrubbingRef.current = false;
              setScrubSec(null);
            }}
            className="group relative flex h-4 flex-1 cursor-pointer items-center"
          >
            <div
              className={`relative h-1.5 w-full overflow-hidden rounded-full transition-all group-hover:h-2 ${
                isLight ? 'bg-slate-900/12' : 'bg-white/15'
              }`}
            >
              <div
                className="h-full rounded-full"
                style={{ width: `${progress}%`, backgroundColor: accent }}
              />
            </div>
            <div
              className="pointer-events-none absolute h-2.5 w-2.5 -translate-x-1/2 rounded-full opacity-0 shadow transition-opacity group-hover:opacity-100"
              style={{
                left: `${progress}%`,
                backgroundColor: accent,
                opacity: scrubSec !== null ? 1 : undefined,
              }}
            />
          </div>
          <span className={`w-8 text-right font-mono text-[10px] tabular-nums ${subText}`}>
            {formatTimeSec(media.durationSec)}
          </span>
        </div>

        <div className="flex items-center justify-center gap-5">
          <button
            onClick={() => postToHost('media:prev')}
            disabled={!media.canSkipPrev}
            className={`flex h-8 w-8 items-center justify-center rounded-full transition ${btnHover} disabled:opacity-35 ${mainText}`}
            title="上一首"
          >
            <SkipBack className="h-4 w-4 fill-current" />
          </button>

          <button
            onClick={() => postToHost('media:toggle')}
            className="flex h-9 w-9 items-center justify-center rounded-full text-slate-950 shadow-md transition active:scale-95"
            style={{ backgroundColor: accent }}
            title={media.isPlaying ? '暂停' : '播放'}
          >
            {media.isPlaying ? (
              <Pause className="h-4 w-4 fill-current" />
            ) : (
              <Play className="ml-0.5 h-4 w-4 fill-current" />
            )}
          </button>

          <button
            onClick={() => postToHost('media:next')}
            disabled={!media.canSkipNext}
            className={`flex h-8 w-8 items-center justify-center rounded-full transition ${btnHover} disabled:opacity-35 ${mainText}`}
            title="下一首"
          >
            <SkipForward className="h-4 w-4 fill-current" />
          </button>
        </div>
      </div>
    </div>
  );
}
