import { useSpectrum } from '../hooks/useSpectrumStore';

interface MiniSpectrumBarsProps {
  enabled: boolean;
  accentColor: string;
  staticBands?: number[];
}

export function MiniSpectrumBars({ enabled, accentColor, staticBands }: MiniSpectrumBarsProps) {
  const liveBands = useSpectrum();
  const source = staticBands ?? liveBands;
  const miniBars = pickMiniSpectrum(source, 5);

  return (
    <div className="flex h-4 items-end gap-[2.5px] pr-0.5">
      {miniBars.map((val, idx) => {
        const scale = enabled
          ? Math.max(0.2, Math.min(1, val))
          : (4 + ((idx * 3) % 8)) / 15;
        return (
          <span
            key={idx}
            className="h-full w-[2.5px] origin-bottom rounded-full will-change-transform"
            style={{
              backgroundColor: accentColor,
              transform: `scaleY(${scale.toFixed(3)})`,
              transition: 'transform 80ms linear',
            }}
          />
        );
      })}
    </div>
  );
}

interface FullSpectrumBarsProps {
  enabled: boolean;
  isPlaying: boolean;
  accentColor: string;
  staticBands?: number[];
}

export function FullSpectrumBars({ enabled, isPlaying, accentColor, staticBands }: FullSpectrumBarsProps) {
  const liveBands = useSpectrum();
  const source = staticBands ?? liveBands;

  const bars =
    source.length >= 20
      ? source.slice(0, 20)
      : Array.from({ length: 20 }, (_, i) => (isPlaying ? 0.12 + ((i * 7) % 10) * 0.03 : 0.06));

  return (
    <div className="my-1.5 flex h-9 items-end justify-between gap-[3px] px-1">
      {bars.map((val, idx) => {
        const scale = enabled
          ? Math.max(0.08, Math.min(1, val))
          : isPlaying
            ? (20 + ((idx * 17) % 45)) / 100
            : 0.1;
        return (
          <div
            key={idx}
            className="h-full flex-1 origin-bottom rounded-full will-change-transform"
            style={{
              background: `linear-gradient(180deg, ${accentColor}, ${accentColor}44)`,
              opacity: isPlaying ? 0.92 : 0.32,
              transform: `scaleY(${scale.toFixed(3)})`,
              transition: 'transform 80ms linear',
            }}
          />
        );
      })}
    </div>
  );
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
