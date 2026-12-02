import { useEffect, useMemo, useRef, useState } from 'react';
import {
  Check,
  Clipboard as ClipboardIcon,
  Pause,
  Pin,
  Play,
  Plus,
  RotateCcw,
  Square,
  StickyNote,
  Timer,
  Trash2,
  X,
} from 'lucide-react';
import { AppConfig, ClipboardItem, NoteItem, PomodoroState, formatTimeSec } from '../types/ipc';
import { postToHost } from '../hooks/useHostBridge';

interface ToolsPanelProps {
  config: AppConfig;
  pomodoro: PomodoroState;
  onPomodoroChange: (next: PomodoroState) => void;
  clipboard: ClipboardItem[];
  notes: NoteItem[];
  isLight: boolean;
  onInputFocusChange: (focused: boolean) => void;
}

type SubTool = 'pomodoro' | 'clipboard' | 'notes';

export function ToolsPanel({
  config,
  pomodoro,
  onPomodoroChange,
  clipboard,
  notes,
  isLight,
  onInputFocusChange,
}: ToolsPanelProps) {
  const availableSubs = useMemo(() => {
    const list: { id: SubTool; label: string; icon: typeof Timer }[] = [];
    if (config.enablePomodoro !== false) list.push({ id: 'pomodoro', label: '番茄钟', icon: Timer });
    if (config.enableClipboard !== false) list.push({ id: 'clipboard', label: `剪贴板 (${clipboard.length})`, icon: ClipboardIcon });
    if (config.enableNotes !== false) list.push({ id: 'notes', label: `便签 (${notes.filter((n) => !n.done).length})`, icon: StickyNote });
    return list;
  }, [config.enablePomodoro, config.enableClipboard, config.enableNotes, clipboard.length, notes]);

  const [sub, setSub] = useState<SubTool>(() => availableSubs[0]?.id ?? 'pomodoro');
  const [clipQuery, setClipQuery] = useState('');
  const [noteDraft, setNoteDraft] = useState('');
  const [copiedId, setCopiedId] = useState<string | null>(null);
  const copiedTimerRef = useRef<number | null>(null);

  useEffect(() => {
    return () => {
      if (copiedTimerRef.current) {
        window.clearTimeout(copiedTimerRef.current);
      }
    };
  }, []);

  useEffect(() => {
    if (availableSubs.length > 0 && !availableSubs.some((s) => s.id === sub)) {
      setSub(availableSubs[0].id);
    }
  }, [availableSubs, sub]);

  const isTimerActive = pomodoro.running || pomodoro.remainingSeconds < pomodoro.totalSeconds;

  const stopPomodoro = () => {
    onPomodoroChange({
      running: false,
      totalSeconds: pomodoro.totalSeconds,
      remainingSeconds: pomodoro.totalSeconds,
      label: pomodoro.label,
    });
  };

  const togglePomodoro = () => {
    if (pomodoro.running) {
      onPomodoroChange({ ...pomodoro, running: false });
    } else {
      onPomodoroChange({
        ...pomodoro,
        running: true,
        remainingSeconds: pomodoro.remainingSeconds <= 0 ? pomodoro.totalSeconds : pomodoro.remainingSeconds,
      });
    }
  };

  const mainText = isLight ? 'text-slate-900' : 'text-white';
  const subText = isLight ? 'text-slate-500' : 'text-white/55';
  const cardBg = isLight ? 'bg-slate-900/[0.05] border-slate-900/10' : 'bg-white/[0.05] border-white/[0.08]';

  const filteredClipboard = clipboard.filter((c) => {
    if (!clipQuery.trim()) return true;
    return c.kind === 'text' && (c.text || '').toLowerCase().includes(clipQuery.toLowerCase());
  });

  const startPreset = (minutes: number, label: string) => {
    onPomodoroChange({
      running: true,
      totalSeconds: minutes * 60,
      remainingSeconds: minutes * 60,
      label,
    });
  };

  const handleCopyClip = (id: string) => {
    postToHost('clipboard:copy', { id });
    setCopiedId(id);
    if (copiedTimerRef.current) window.clearTimeout(copiedTimerRef.current);
    copiedTimerRef.current = window.setTimeout(() => {
      setCopiedId((prev) => (prev === id ? null : prev));
      copiedTimerRef.current = null;
    }, 1100);
  };

  const handleAddNote = () => {
    if (!noteDraft.trim()) return;
    postToHost('notes:add', { text: noteDraft.trim() });
    setNoteDraft('');
  };

  const pct = pomodoro.totalSeconds > 0 ? ((pomodoro.totalSeconds - pomodoro.remainingSeconds) / pomodoro.totalSeconds) * 100 : 0;

  return (
    <div className="flex h-[182px] flex-col gap-2">
      {/* Sub-tool switcher */}
      <div className="flex items-center gap-1.5">
        {availableSubs.map(({ id, label, icon: Icon }) => {
          const active = sub === id;
          return (
            <button
              key={id}
              onClick={() => setSub(id)}
              className={`flex items-center gap-1 rounded-full px-2.5 py-1 text-[11px] font-medium transition ${
                active
                  ? isLight
                    ? 'bg-slate-900 text-white'
                    : 'bg-white/18 text-white'
                  : isLight
                    ? 'text-slate-600 hover:bg-slate-900/8'
                    : 'text-white/60 hover:bg-white/8 hover:text-white/90'
              }`}
            >
              <Icon className="h-3 w-3" />
              {label}
            </button>
          );
        })}
      </div>

      {/* Sub 1: Pomodoro / Countdown */}
      {sub === 'pomodoro' && config.enablePomodoro !== false && (
        <div className={`flex flex-1 flex-col justify-between rounded-2xl border p-3 ${cardBg}`}>
          <div className="flex items-center justify-between">
            <div>
              <div className="flex items-center gap-1.5">
                <span className={`text-[11px] font-medium ${subText}`}>{pomodoro.label}</span>
                {pomodoro.running && (
                  <span className="rounded-full bg-rose-500/20 px-1.5 py-0.5 text-[9.5px] font-medium text-rose-400">
                    计时中
                  </span>
                )}
              </div>
              <div className={`font-mono text-[28px] font-bold leading-tight tabular-nums ${mainText}`}>
                {formatTimeSec(pomodoro.remainingSeconds)}
              </div>
            </div>

            <div className="flex items-center gap-1.5">
              <button
                onClick={togglePomodoro}
                className="flex h-9 w-9 items-center justify-center rounded-full bg-rose-500 text-white shadow-md transition hover:bg-rose-400 active:scale-95"
                title={pomodoro.running ? '暂停' : '开始'}
              >
                {pomodoro.running ? <Pause className="h-4 w-4 fill-current" /> : <Play className="ml-0.5 h-4 w-4 fill-current" />}
              </button>

              {isTimerActive && (
                <button
                  onClick={stopPomodoro}
                  className="flex h-8 items-center gap-1 rounded-full bg-rose-500/18 px-2.5 text-[11px] font-medium text-rose-400 transition hover:bg-rose-500/30 active:scale-95"
                  title="结束并关闭本次番茄钟"
                >
                  <Square className="h-3 w-3 fill-current" />
                  停止
                </button>
              )}

              <button
                onClick={stopPomodoro}
                className={`flex h-8 w-8 items-center justify-center rounded-full transition ${
                  isLight ? 'bg-slate-900/10 text-slate-700 hover:bg-slate-900/15' : 'bg-white/10 text-white/80 hover:bg-white/15'
                }`}
                title="重置"
              >
                <RotateCcw className="h-3.5 w-3.5" />
              </button>
            </div>
          </div>

          <div className={`h-1.5 overflow-hidden rounded-full ${isLight ? 'bg-slate-900/10' : 'bg-white/10'}`}>
            <div
              className="h-full rounded-full bg-gradient-to-r from-rose-500 to-orange-400 transition-all duration-300"
              style={{ width: `${Math.max(0, Math.min(100, pct))}%` }}
            />
          </div>

          <div className="flex items-center gap-1.5">
            {[
              { min: 25, label: '专注 25m' },
              { min: 15, label: '短专注 15m' },
              { min: 5, label: '休息 5m' },
              { min: 1, label: '测试 1m' },
            ].map((p) => (
              <button
                key={p.min}
                onClick={() => startPreset(p.min, p.label)}
                className={`flex-1 rounded-xl py-1 text-[10.5px] font-medium transition ${
                  isLight ? 'bg-slate-900/8 text-slate-700 hover:bg-slate-900/15' : 'bg-white/8 text-white/80 hover:bg-white/15'
                }`}
              >
                {p.label}
              </button>
            ))}
          </div>
        </div>
      )}

      {/* Sub 2: Clipboard History */}
      {sub === 'clipboard' && config.enableClipboard !== false && (
        <div className="flex flex-1 flex-col gap-1.5 overflow-hidden">
          <div className="flex items-center gap-1.5">
            <input
              value={clipQuery}
              onChange={(e) => setClipQuery(e.target.value)}
              onMouseDown={() => onInputFocusChange(true)}
              onFocus={() => onInputFocusChange(true)}
              onBlur={() => onInputFocusChange(false)}
              placeholder="搜索剪贴板历史..."
              className={`h-7 flex-1 rounded-xl border px-2.5 text-[11px] outline-none ${
                isLight
                  ? 'border-slate-900/15 bg-white/80 text-slate-900 placeholder:text-slate-400'
                  : 'border-white/10 bg-white/[0.07] text-white placeholder:text-white/40'
              }`}
            />
            <button
              onClick={() => postToHost('clipboard:togglePause')}
              className={`rounded-xl px-2 py-1 text-[10.5px] font-medium transition ${
                config.clipboardPaused
                  ? 'bg-amber-500/20 text-amber-500'
                  : isLight
                    ? 'bg-slate-900/8 text-slate-700 hover:bg-slate-900/14'
                    : 'bg-white/8 text-white/70 hover:bg-white/14'
              }`}
            >
              {config.clipboardPaused ? '已暂停' : '监听中'}
            </button>
            <button
              onClick={() => postToHost('clipboard:clear')}
              className={`rounded-xl p-1.5 transition hover:bg-rose-500/20 hover:text-rose-400 ${
                isLight ? 'bg-slate-900/8 text-slate-600' : 'bg-white/8 text-white/60'
              }`}
              title="清空未置顶项"
            >
              <Trash2 className="h-3 w-3" />
            </button>
          </div>

          <div className="island-scroll flex-1 space-y-1 overflow-y-auto pr-0.5">
            {filteredClipboard.length === 0 ? (
              <div className={`flex h-full items-center justify-center text-[11.5px] ${subText}`}>
                复制文字或截图后将自动出现在这里
              </div>
            ) : (
              filteredClipboard.map((item) => (
                <div
                  key={item.id}
                  onClick={() => handleCopyClip(item.id)}
                  className={`group flex cursor-pointer items-center justify-between gap-2 rounded-xl border px-2.5 py-1.5 transition ${cardBg}`}
                >
                  <div className="min-w-0 flex-1">
                    {item.kind === 'image' && item.imageBase64 ? (
                      <div className="flex items-center gap-2">
                        <img src={item.imageBase64} alt="" className="h-7 w-10 rounded object-cover" />
                        <span className={`text-[11px] ${subText}`}>截图图片 · 点击重新复制</span>
                      </div>
                    ) : (
                      <div className={`truncate text-[11.5px] ${mainText}`}>{item.text}</div>
                    )}
                  </div>

                  <div className="flex shrink-0 items-center gap-1">
                    {copiedId === item.id && <Check className="h-3.5 w-3.5 text-emerald-400" />}
                    <button
                      onClick={(e) => {
                        e.stopPropagation();
                        postToHost('clipboard:pin', { id: item.id });
                      }}
                      className={`rounded p-1 transition ${
                        item.pinned
                          ? 'text-amber-500'
                          : isLight
                            ? 'text-slate-400 opacity-0 group-hover:opacity-100 hover:text-slate-800'
                            : 'text-white/40 opacity-0 group-hover:opacity-100 hover:text-white'
                      }`}
                      title="置顶"
                    >
                      <Pin className="h-3 w-3" />
                    </button>
                    <button
                      onClick={(e) => {
                        e.stopPropagation();
                        postToHost('clipboard:delete', { id: item.id });
                      }}
                      className={`rounded p-1 opacity-0 transition group-hover:opacity-100 hover:text-rose-400 ${
                        isLight ? 'text-slate-400' : 'text-white/40'
                      }`}
                      title="删除"
                    >
                      <X className="h-3 w-3" />
                    </button>
                  </div>
                </div>
              ))
            )}
          </div>
        </div>
      )}

      {/* Sub 3: Quick Notes / Todo */}
      {sub === 'notes' && config.enableNotes !== false && (
        <div className="flex flex-1 flex-col gap-1.5 overflow-hidden">
          <div className="flex items-center gap-1.5">
            <input
              value={noteDraft}
              onChange={(e) => setNoteDraft(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter') handleAddNote();
              }}
              onMouseDown={() => onInputFocusChange(true)}
              onFocus={() => onInputFocusChange(true)}
              onBlur={() => onInputFocusChange(false)}
              placeholder="记一条灵感或待办，回车添加..."
              className={`h-7 flex-1 rounded-xl border px-2.5 text-[11px] outline-none ${
                isLight
                  ? 'border-slate-900/15 bg-white/80 text-slate-900 placeholder:text-slate-400'
                  : 'border-white/10 bg-white/[0.07] text-white placeholder:text-white/40'
              }`}
            />
            <button
              onClick={handleAddNote}
              className={`flex h-7 w-7 items-center justify-center rounded-xl transition ${
                isLight
                  ? 'bg-sky-500 text-white hover:bg-sky-600'
                  : 'bg-sky-500/25 text-sky-300 hover:bg-sky-500/35'
              }`}
              title="添加"
            >
              <Plus className="h-3.5 w-3.5" />
            </button>
          </div>

          <div className="island-scroll flex-1 space-y-1 overflow-y-auto pr-0.5">
            {notes.length === 0 ? (
              <div className={`flex h-full items-center justify-center text-[11.5px] ${subText}`}>
                暂无快捷便签，随时记录待办事项
              </div>
            ) : (
              notes.map((n) => (
                <div key={n.id} className={`group flex items-center justify-between gap-2 rounded-xl border px-2.5 py-1.5 ${cardBg}`}>
                  <button
                    onClick={() => postToHost('notes:toggle', { id: n.id })}
                    className="flex min-w-0 flex-1 items-center gap-2 text-left"
                  >
                    <span
                      className={`flex h-4 w-4 shrink-0 items-center justify-center rounded-md border transition ${
                        n.done
                          ? 'border-emerald-400 bg-emerald-500/25 text-emerald-300'
                          : isLight
                            ? 'border-slate-400'
                            : 'border-white/30'
                      }`}
                    >
                      {n.done && <Check className="h-2.5 w-2.5" />}
                    </span>
                    <span className={`truncate text-[11.5px] ${n.done ? `line-through ${subText}` : mainText}`}>
                      {n.text}
                    </span>
                  </button>
                  <button
                    onClick={() => postToHost('notes:delete', { id: n.id })}
                    className={`rounded p-1 opacity-0 transition group-hover:opacity-100 hover:text-rose-400 ${
                      isLight ? 'text-slate-400' : 'text-white/40'
                    }`}
                  >
                    <X className="h-3 w-3" />
                  </button>
                </div>
              ))
            )}
          </div>
        </div>
      )}
    </div>
  );
}
