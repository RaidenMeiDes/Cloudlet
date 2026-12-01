import { useRef, useState } from 'react';
import {
  Check,
  ClipboardPaste,
  FileText,
  Folder,
  FolderOpen,
  GripVertical,
  Image as ImageIcon,
  Layers,
  Plus,
  Trash2,
  UploadCloud,
  X,
} from 'lucide-react';
import { ShelfItem, formatBytes } from '../types/ipc';
import { postToHost } from '../hooks/useHostBridge';

interface ShelfPanelProps {
  items: ShelfItem[];
  dragHovering: boolean;
  isLight: boolean;
}

export function ShelfPanel({ items, dragHovering, isLight }: ShelfPanelProps) {
  const [selectedIds, setSelectedIds] = useState<string[]>([]);
  const dragStartRef = useRef<{ mode: 'single' | 'batch'; id?: string; x: number; y: number } | null>(null);

  const mainText = isLight ? 'text-slate-900' : 'text-white';
  const subText = isLight ? 'text-slate-500' : 'text-white/55';
  const cardBg = isLight
    ? 'bg-slate-900/[0.05] hover:bg-slate-900/[0.09] border-slate-900/10'
    : 'bg-white/[0.05] hover:bg-white/[0.09] border-white/[0.08]';

  const activeSelected = selectedIds.filter((id) => items.some((i) => i.id === id && i.exists));
  const validCount = items.filter((i) => i.exists).length;

  const toggleSelect = (id: string) => {
    setSelectedIds((prev) => (prev.includes(id) ? prev.filter((x) => x !== id) : [...prev, id]));
  };

  const handleCardPointerDown = (e: React.PointerEvent, item: ShelfItem) => {
    if (e.button !== 0 || !item.exists) return;
    if ((e.target as HTMLElement).closest('button')) return;
    dragStartRef.current = { mode: 'single', id: item.id, x: e.clientX, y: e.clientY };
  };

  const handleBatchPointerDown = (e: React.PointerEvent) => {
    if (e.button !== 0 || validCount === 0) return;
    dragStartRef.current = { mode: 'batch', x: e.clientX, y: e.clientY };
  };

  const handlePointerMove = (e: React.PointerEvent) => {
    const start = dragStartRef.current;
    if (!start) return;
    const dx = e.clientX - start.x;
    const dy = e.clientY - start.y;
    if (dx * dx + dy * dy > 30) {
      dragStartRef.current = null;
      if (start.mode === 'batch') {
        postToHost('shelf:dragOutMultiple', { ids: activeSelected });
      } else if (start.id) {
        if (activeSelected.length > 1 && activeSelected.includes(start.id)) {
          postToHost('shelf:dragOutMultiple', { ids: activeSelected });
        } else {
          postToHost('shelf:dragOut', { id: start.id });
        }
      }
    }
  };

  const handlePointerUp = () => {
    dragStartRef.current = null;
  };

  return (
    <div
      className="flex h-[182px] flex-col gap-2"
      onPointerMove={handlePointerMove}
      onPointerUp={handlePointerUp}
      onPointerCancel={handlePointerUp}
    >
      {/* Action header */}
      <div className="flex items-center justify-between gap-1.5">
        <div className="flex items-center gap-1.5">
          <button
            onClick={() => postToHost('shelf:pickFiles')}
            className={`flex items-center gap-1 rounded-full px-2.5 py-1 text-[10.5px] font-medium transition ${
              isLight
                ? 'bg-sky-500/15 text-sky-700 hover:bg-sky-500/25'
                : 'bg-sky-500/20 text-sky-300 hover:bg-sky-500/30'
            }`}
          >
            <Plus className="h-3 w-3" />
            添加
          </button>

          <button
            onClick={() => postToHost('shelf:pasteClipboard')}
            className={`flex items-center gap-1 rounded-full px-2.5 py-1 text-[10.5px] font-medium transition ${
              isLight
                ? 'bg-violet-500/15 text-violet-700 hover:bg-violet-500/25'
                : 'bg-violet-500/20 text-violet-300 hover:bg-violet-500/30'
            }`}
            title="一键将剪贴板中的截图、文本或文件收入暂存架"
          >
            <ClipboardPaste className="h-3 w-3" />
            粘贴剪贴板
          </button>
        </div>

        <div className="flex items-center gap-1.5">
          {validCount > 0 && (
            <div
              onPointerDown={handleBatchPointerDown}
              className={`flex cursor-grab items-center gap-1 rounded-full px-2.5 py-1 text-[10.5px] font-medium transition active:cursor-grabbing ${
                isLight
                  ? 'bg-emerald-500/15 text-emerald-700 hover:bg-emerald-500/25'
                  : 'bg-emerald-500/20 text-emerald-300 hover:bg-emerald-500/30'
              }`}
              title="按住拖出到微信、资源管理器或浏览器"
            >
              <Layers className="h-3 w-3" />
              {activeSelected.length > 0 ? `拖出选中 (${activeSelected.length})` : `拖出全部 (${validCount})`}
            </div>
          )}

          {items.length > 0 && (
            <button
              onClick={() => {
                setSelectedIds([]);
                postToHost('shelf:clear');
              }}
              className={`flex items-center gap-1 rounded-full px-2 py-1 text-[10.5px] transition hover:bg-rose-500/20 hover:text-rose-400 ${
                isLight ? 'bg-slate-900/8 text-slate-600' : 'bg-white/[0.07] text-white/65'
              }`}
              title="清空暂存架"
            >
              <Trash2 className="h-3 w-3" />
            </button>
          )}
        </div>
      </div>

      {/* Empty drop zone or Stashed grid */}
      {items.length === 0 || dragHovering ? (
        <div
          className={`flex flex-1 flex-col items-center justify-center gap-1.5 rounded-2xl border border-dashed transition ${
            dragHovering
              ? 'border-sky-400 bg-sky-500/15 text-sky-400'
              : isLight
                ? 'border-slate-900/20 bg-slate-900/[0.03] text-slate-500'
                : 'border-white/15 bg-white/[0.03] text-white/55'
          }`}
        >
          <UploadCloud className="h-7 w-7" />
          <div className="text-[12.5px] font-medium">
            {dragHovering ? '松开即可收入灵动暂存架' : '拖入文件，或点击上方「粘贴剪贴板」'}
          </div>
          <div className="text-[10.5px] opacity-75">
            支持单卡片拖出，也支持勾选后一键批量拖进微信/文件夹
          </div>
        </div>
      ) : (
        <div className="island-scroll grid flex-1 grid-cols-2 gap-1.5 overflow-y-auto pr-0.5">
          {items.map((item) => {
            const isSelected = activeSelected.includes(item.id);
            return (
              <div
                key={item.id}
                onPointerDown={(e) => handleCardPointerDown(e, item)}
                onDoubleClick={() => postToHost('shelf:open', { id: item.id })}
                className={`group relative flex cursor-grab items-center gap-1.5 rounded-xl border p-1.5 transition active:cursor-grabbing ${cardBg} ${
                  isSelected ? 'ring-1 ring-emerald-400/70 border-emerald-400/50' : ''
                } ${!item.exists ? 'opacity-45' : ''}`}
                title={`${item.path}\n按住拖动可原生拖出到其他应用，双击打开`}
              >
                <button
                  onClick={() => toggleSelect(item.id)}
                  className={`flex h-4 w-4 shrink-0 items-center justify-center rounded-md border transition ${
                    isSelected
                      ? 'border-emerald-400 bg-emerald-500/25 text-emerald-400'
                      : isLight
                        ? 'border-slate-400/60 opacity-45 group-hover:opacity-100'
                        : 'border-white/25 opacity-35 group-hover:opacity-100'
                  }`}
                  title="勾选以批量拖出"
                >
                  {isSelected ? <Check className="h-2.5 w-2.5" /> : <GripVertical className="h-2.5 w-2.5 opacity-60" />}
                </button>

                <div className="flex h-8 w-8 shrink-0 items-center justify-center overflow-hidden rounded-lg bg-black/20">
                  {item.thumbnailBase64 ? (
                    <img src={item.thumbnailBase64} alt="" className="h-full w-full object-contain" />
                  ) : item.kind === 'folder' ? (
                    <Folder className="h-4 w-4 text-amber-400" />
                  ) : item.kind === 'image' ? (
                    <ImageIcon className="h-4 w-4 text-sky-400" />
                  ) : (
                    <FileText className="h-4 w-4 text-violet-400" />
                  )}
                </div>

                <div className="min-w-0 flex-1">
                  <div className={`truncate text-[11.5px] font-medium ${mainText}`}>{item.name}</div>
                  <div className={`flex items-center gap-1.5 text-[9.5px] ${subText}`}>
                    <span>{!item.exists ? '原文件已移动' : item.kind === 'folder' ? '文件夹' : formatBytes(item.sizeBytes)}</span>
                    {item.isCachedTemp && (
                      <span className="rounded bg-amber-500/20 px-1 text-[8.5px] text-amber-400">缓存</span>
                    )}
                  </div>
                </div>

                <div className="flex shrink-0 items-center gap-0.5 opacity-0 transition group-hover:opacity-100">
                  <button
                    onClick={() => postToHost('shelf:reveal', { id: item.id })}
                    className={`rounded-md p-1 transition ${
                      isLight
                        ? 'text-slate-500 hover:bg-slate-900/10 hover:text-slate-900'
                        : 'text-white/65 hover:bg-white/15 hover:text-white'
                    }`}
                    title="在资源管理器中定位"
                  >
                    <FolderOpen className="h-3 w-3" />
                  </button>
                  <button
                    onClick={() => postToHost('shelf:remove', { id: item.id })}
                    className={`rounded-md p-1 transition hover:bg-rose-500/20 hover:text-rose-400 ${
                      isLight ? 'text-slate-500' : 'text-white/65'
                    }`}
                    title="移除"
                  >
                    <X className="h-3 w-3" />
                  </button>
                </div>
              </div>
            );
          })}
        </div>
      )}
    </div>
  );
}
