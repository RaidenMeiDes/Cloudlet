import { ArrowDown, ArrowUp, Cpu, Flame, Gauge, MemoryStick, ShieldCheck, ShieldAlert } from 'lucide-react';
import { HardwareStats, formatSpeed } from '../types/ipc';
import { postToHost } from '../hooks/useHostBridge';

interface MonitorPanelProps {
  hardware: HardwareStats;
  isLight: boolean;
}

export function MonitorPanel({ hardware, isLight }: MonitorPanelProps) {
  const mainText = isLight ? 'text-slate-900' : 'text-white';
  const subText = isLight ? 'text-slate-500' : 'text-white/65';

  const cpuCard = isLight
    ? 'bg-gradient-to-br from-violet-50/90 to-white/80 border-violet-200/70'
    : 'bg-gradient-to-br from-violet-500/15 to-white/[0.06] border-violet-300/20';
  const gpuCard = isLight
    ? 'bg-gradient-to-br from-sky-50/90 to-white/80 border-sky-200/70'
    : 'bg-gradient-to-br from-sky-500/15 to-white/[0.06] border-sky-300/20';
  const ramCard = isLight
    ? 'bg-gradient-to-br from-emerald-50/90 to-white/80 border-emerald-200/70'
    : 'bg-gradient-to-br from-emerald-500/15 to-white/[0.06] border-emerald-300/20';
  const netBar = isLight
    ? 'bg-white/75 border-slate-200/80'
    : 'bg-white/[0.08] border-white/[0.12]';

  return (
    <div className="flex h-[182px] flex-col justify-between gap-2.5">
      {/* Top 3 pastel-glass telemetry cards */}
      <div className="grid grid-cols-3 gap-2">
        {/* CPU */}
        <div className={`rounded-2xl border p-2.5 shadow-xs ${cpuCard}`}>
          <div className="mb-1.5 flex items-center justify-between">
            <span className={`flex items-center gap-1 text-[11px] font-semibold ${isLight ? 'text-violet-600' : 'text-violet-300'}`}>
              <Cpu className="h-3.5 w-3.5" />
              CPU
            </span>
            {hardware.cpuTemp != null && (
              <span className={`flex items-center gap-0.5 font-mono text-[10px] font-medium ${isLight ? 'text-amber-600' : 'text-amber-300'}`}>
                <Flame className="h-2.5 w-2.5" />
                {Math.round(hardware.cpuTemp)}°C
              </span>
            )}
          </div>
          <div className={`font-mono text-[20px] font-bold leading-none tabular-nums ${mainText}`}>
            {Math.round(hardware.cpuUsage)}
            <span className={`ml-0.5 text-[11px] font-normal ${subText}`}>%</span>
          </div>
          <div className={`mt-2 h-1.5 overflow-hidden rounded-full ${isLight ? 'bg-violet-950/10' : 'bg-white/12'}`}>
            <div
              className="h-full rounded-full bg-gradient-to-r from-violet-500 to-fuchsia-400 transition-all duration-500"
              style={{ width: `${Math.min(100, hardware.cpuUsage)}%` }}
            />
          </div>
        </div>

        {/* GPU */}
        <div className={`rounded-2xl border p-2.5 shadow-xs ${gpuCard}`}>
          <div className="mb-1.5 flex items-center justify-between">
            <span className={`flex items-center gap-1 text-[11px] font-semibold ${isLight ? 'text-sky-600' : 'text-sky-300'}`}>
              <Gauge className="h-3.5 w-3.5" />
              GPU
            </span>
            {hardware.gpuTemp != null && (
              <span className={`flex items-center gap-0.5 font-mono text-[10px] font-medium ${isLight ? 'text-amber-600' : 'text-amber-300'}`}>
                <Flame className="h-2.5 w-2.5" />
                {Math.round(hardware.gpuTemp)}°C
              </span>
            )}
          </div>
          <div className={`font-mono text-[20px] font-bold leading-none tabular-nums ${mainText}`}>
            {hardware.gpuUsage != null ? Math.round(hardware.gpuUsage) : '--'}
            <span className={`ml-0.5 text-[11px] font-normal ${subText}`}>%</span>
          </div>
          <div className={`mt-2 h-1.5 overflow-hidden rounded-full ${isLight ? 'bg-sky-950/10' : 'bg-white/12'}`}>
            <div
              className="h-full rounded-full bg-gradient-to-r from-sky-500 to-cyan-400 transition-all duration-500"
              style={{ width: `${Math.min(100, hardware.gpuUsage ?? 0)}%` }}
            />
          </div>
        </div>

        {/* RAM */}
        <div className={`rounded-2xl border p-2.5 shadow-xs ${ramCard}`}>
          <div className="mb-1.5 flex items-center justify-between">
            <span className={`flex items-center gap-1 text-[11px] font-semibold ${isLight ? 'text-emerald-600' : 'text-emerald-300'}`}>
              <MemoryStick className="h-3.5 w-3.5" />
              内存
            </span>
            <span className={`font-mono text-[10px] font-medium tabular-nums ${subText}`}>
              {hardware.ramUsedGb.toFixed(1)}G
            </span>
          </div>
          <div className={`font-mono text-[20px] font-bold leading-none tabular-nums ${mainText}`}>
            {Math.round(hardware.ramUsage)}
            <span className={`ml-0.5 text-[11px] font-normal ${subText}`}>%</span>
          </div>
          <div className={`mt-2 h-1.5 overflow-hidden rounded-full ${isLight ? 'bg-emerald-950/10' : 'bg-white/12'}`}>
            <div
              className="h-full rounded-full bg-gradient-to-r from-emerald-500 to-teal-400 transition-all duration-500"
              style={{ width: `${Math.min(100, hardware.ramUsage)}%` }}
            />
          </div>
        </div>
      </div>

      {/* Bottom: Network speed + Safety mode status */}
      <div className={`flex items-center justify-between rounded-2xl border px-3 py-2 shadow-xs ${netBar}`}>
        <div className="flex items-center gap-4">
          <div className="flex items-center gap-1.5">
            <ArrowDown className="h-3.5 w-3.5 text-sky-500" />
            <div>
              <div className={`text-[9.5px] leading-none ${subText}`}>下载</div>
              <div className={`font-mono text-[12px] font-semibold tabular-nums ${mainText}`}>
                {formatSpeed(hardware.netDownBps)}
              </div>
            </div>
          </div>

          <div className="flex items-center gap-1.5">
            <ArrowUp className="h-3.5 w-3.5 text-emerald-500" />
            <div>
              <div className={`text-[9.5px] leading-none ${subText}`}>上传</div>
              <div className={`font-mono text-[12px] font-semibold tabular-nums ${mainText}`}>
                {formatSpeed(hardware.netUpBps)}
              </div>
            </div>
          </div>
        </div>

        <button
          onClick={() => postToHost('app:openSettings')}
          className={`flex items-center gap-1 rounded-full px-2.5 py-1 text-[10px] font-semibold transition ${
            hardware.isAdminSensorActive
              ? isLight
                ? 'bg-amber-100 text-amber-700 hover:bg-amber-200'
                : 'bg-amber-400/20 text-amber-200 hover:bg-amber-400/30'
              : isLight
                ? 'bg-emerald-100 text-emerald-700 hover:bg-emerald-200'
                : 'bg-emerald-400/20 text-emerald-200 hover:bg-emerald-400/30'
          }`}
          title="点击打开设置查看传感器模式"
        >
          {hardware.isAdminSensorActive ? (
            <>
              <ShieldAlert className="h-3 w-3" />
              高精度传感器
            </>
          ) : (
            <>
              <ShieldCheck className="h-3 w-3" />
              安全用户态
            </>
          )}
        </button>
      </div>
    </div>
  );
}
