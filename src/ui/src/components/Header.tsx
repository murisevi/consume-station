import { Layers, RefreshCw, Settings, Sparkles } from 'lucide-react';
import type { AppStatePayload } from '../types';

interface HeaderProps {
  state: AppStatePayload;
  view: 'quotas' | 'timeline' | 'settings';
  onViewChange: (view: 'quotas' | 'timeline' | 'settings') => void;
  onRefresh: () => void;
  onToggleMiniPill: () => void;
}

export function Header({
  state,
  view,
  onViewChange,
  onRefresh,
  onToggleMiniPill,
}: HeaderProps) {
  return (
    <header className="shrink-0 border-b border-white/[0.07] bg-[#11141c] px-4 pt-3 pb-2.5">
      <div className="flex items-center justify-between gap-2">
        <div className="flex items-center gap-2.5">
          <div className="flex h-7 w-7 items-center justify-center rounded-lg bg-gradient-to-br from-emerald-500/20 via-sky-500/20 to-amber-500/20 ring-1 ring-white/10">
            <span className="flex items-end gap-[2px] h-3.5">
              <span className="w-[3px] h-3.5 rounded-sm bg-emerald-400" />
              <span className="w-[3px] h-2.5 rounded-sm bg-amber-400" />
              <span className="w-[3px] h-3 rounded-sm bg-sky-400" />
            </span>
          </div>
          <div>
            <div className="flex items-center gap-1.5">
              <h1 className="text-[13px] font-semibold tracking-tight text-zinc-100">
                Consume Station
              </h1>
              <span className="rounded bg-white/[0.06] px-1.5 py-0.5 text-[10px] font-medium text-zinc-400">
                {state.settings.hotkey}
              </span>
            </div>
          </div>
        </div>

        <div className="flex items-center gap-1">
          <button
            type="button"
            onClick={onRefresh}
            disabled={state.isRefreshing}
            title="Actualizar cuotas"
            className="flex h-7 w-7 items-center justify-center rounded-md text-zinc-400 transition hover:bg-white/[0.07] hover:text-zinc-100 disabled:opacity-50"
          >
            <RefreshCw className={`h-3.5 w-3.5 ${state.isRefreshing ? 'animate-spin text-sky-400' : ''}`} />
          </button>

          <button
            type="button"
            onClick={onToggleMiniPill}
            title={state.settings.showMiniPill ? 'Ocultar Mini-Pill flotante' : 'Mostrar Mini-Pill flotante'}
            className={`flex h-7 w-7 items-center justify-center rounded-md transition ${
              state.settings.showMiniPill
                ? 'bg-sky-500/20 text-sky-300 ring-1 ring-sky-500/30'
                : 'text-zinc-400 hover:bg-white/[0.07] hover:text-zinc-100'
            }`}
          >
            <Layers className="h-3.5 w-3.5" />
          </button>

          <button
            type="button"
            onClick={() => onViewChange(view === 'settings' ? 'quotas' : 'settings')}
            title="Ajustes y conexiones"
            className={`flex h-7 w-7 items-center justify-center rounded-md transition ${
              view === 'settings'
                ? 'bg-white/[0.12] text-zinc-100'
                : 'text-zinc-400 hover:bg-white/[0.07] hover:text-zinc-100'
            }`}
          >
            <Settings className="h-3.5 w-3.5" />
          </button>
        </div>
      </div>

      {state.recommendationReason && view !== 'settings' && (
        <div className="mt-2.5 flex items-center gap-2 rounded-lg border border-emerald-500/20 bg-emerald-500/[0.07] px-2.5 py-1.5">
          <Sparkles className="h-3.5 w-3.5 shrink-0 text-emerald-400" />
          <p className="truncate text-[11.5px] text-emerald-200">
            <span className="font-medium text-emerald-300">Mejor ahora:</span>{' '}
            {state.recommendationReason}
          </p>
        </div>
      )}

      {view !== 'settings' && (
        <div className="mt-2.5 grid grid-cols-2 gap-1 rounded-lg bg-black/30 p-0.5 ring-1 ring-white/[0.06]">
          <button
            type="button"
            onClick={() => onViewChange('quotas')}
            className={`rounded-md py-1 text-[11.5px] font-medium transition ${
              view === 'quotas'
                ? 'bg-white/[0.1] text-zinc-100 shadow-sm'
                : 'text-zinc-400 hover:text-zinc-200'
            }`}
          >
            Cuotas
          </button>
          <button
            type="button"
            onClick={() => onViewChange('timeline')}
            className={`rounded-md py-1 text-[11.5px] font-medium transition ${
              view === 'timeline'
                ? 'bg-white/[0.1] text-zinc-100 shadow-sm'
                : 'text-zinc-400 hover:text-zinc-200'
            }`}
          >
            Resets y uso T3
          </button>
        </div>
      )}
    </header>
  );
}
