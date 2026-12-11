import { useState } from 'react';
import { X } from 'lucide-react';
import type { ManualIngestInput, ProviderSnapshot } from '../types';

interface ManualSyncModalProps {
  provider: ProviderSnapshot;
  onClose: () => void;
  onSubmit: (payload: ManualIngestInput) => void;
}

export function ManualSyncModal({ provider, onClose, onSubmit }: ManualSyncModalProps) {
  const [rem5h, setRem5h] = useState<string>(
    provider.primaryWindow ? String(Math.round(provider.primaryWindow.remainingPercent)) : '80'
  );
  const [resetHours5h, setResetHours5h] = useState<string>('4');
  const [rem7d, setRem7d] = useState<string>(
    provider.secondaryWindow ? String(Math.round(provider.secondaryWindow.remainingPercent)) : ''
  );
  const [resetDays7d, setResetDays7d] = useState<string>('');

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const now = Math.floor(Date.now() / 1000);
    const parsed5h = Math.max(0, Math.min(100, Number(rem5h) || 0));
    const parsedHrs5h = Number(resetHours5h);

    const payload: ManualIngestInput = {
      provider: provider.providerId,
      source: 'manual',
      primary: {
        id: 'primary',
        label: 'Ventana 5h',
        remainingPercent: parsed5h,
        windowDurationMins: 300,
        resetsAtUnix: parsedHrs5h > 0 ? now + Math.round(parsedHrs5h * 3600) : undefined,
      },
    };

    if (rem7d.trim() !== '') {
      const parsed7d = Math.max(0, Math.min(100, Number(rem7d) || 0));
      const parsedDays7d = Number(resetDays7d);
      payload.secondary = {
        id: 'secondary',
        label: 'Ventana 7d',
        remainingPercent: parsed7d,
        windowDurationMins: 10080,
        resetsAtUnix: parsedDays7d > 0 ? now + Math.round(parsedDays7d * 86400) : undefined,
      };
    }

    onSubmit(payload);
    onClose();
  };

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/70 p-4 backdrop-blur-[2px]">
      <div className="w-full max-w-[360px] rounded-xl border border-white/10 bg-[#151924] p-4 shadow-2xl">
        <div className="flex items-center justify-between">
          <div className="flex items-center gap-2">
            <span
              className="h-2.5 w-2.5 rounded-full"
              style={{ backgroundColor: provider.accentColor }}
            />
            <h3 className="text-[13px] font-semibold text-zinc-100">
              Sincronizar {provider.displayName}
            </h3>
          </div>
          <button
            type="button"
            onClick={onClose}
            className="rounded p-1 text-zinc-400 hover:bg-white/[0.08] hover:text-zinc-200"
          >
            <X className="h-3.5 w-3.5" />
          </button>
        </div>

        <p className="mt-1 text-[11px] text-zinc-400">
          Introduce rápidamente el % restante y cuánto falta para el reset. La cuenta atrás correrá sola sin red.
        </p>

        <form onSubmit={handleSubmit} className="mt-3 space-y-3">
          <div className="grid grid-cols-2 gap-2.5">
            <label className="block">
              <span className="text-[11px] text-zinc-300">% restante (5h)</span>
              <input
                type="number"
                min={0}
                max={100}
                value={rem5h}
                onChange={(e) => setRem5h(e.target.value)}
                required
                className="mt-1 w-full rounded-lg border border-white/10 bg-black/40 px-2.5 py-1.5 text-[12.5px] text-zinc-100 outline-none focus:border-sky-500/60"
              />
            </label>
            <label className="block">
              <span className="text-[11px] text-zinc-300">Reset en (horas)</span>
              <input
                type="number"
                min={0}
                max={168}
                step="0.25"
                value={resetHours5h}
                onChange={(e) => setResetHours5h(e.target.value)}
                className="mt-1 w-full rounded-lg border border-white/10 bg-black/40 px-2.5 py-1.5 text-[12.5px] text-zinc-100 outline-none focus:border-sky-500/60"
              />
            </label>
          </div>

          <div className="grid grid-cols-2 gap-2.5">
            <label className="block">
              <span className="text-[11px] text-zinc-400">% restante (7d, opc.)</span>
              <input
                type="number"
                min={0}
                max={100}
                placeholder="ej. 85"
                value={rem7d}
                onChange={(e) => setRem7d(e.target.value)}
                className="mt-1 w-full rounded-lg border border-white/10 bg-black/40 px-2.5 py-1.5 text-[12.5px] text-zinc-100 placeholder:text-zinc-600 outline-none focus:border-sky-500/60"
              />
            </label>
            <label className="block">
              <span className="text-[11px] text-zinc-400">Reset 7d (días)</span>
              <input
                type="number"
                min={0}
                max={30}
                step="0.5"
                placeholder="ej. 5"
                value={resetDays7d}
                onChange={(e) => setResetDays7d(e.target.value)}
                className="mt-1 w-full rounded-lg border border-white/10 bg-black/40 px-2.5 py-1.5 text-[12.5px] text-zinc-100 placeholder:text-zinc-600 outline-none focus:border-sky-500/60"
              />
            </label>
          </div>

          <div className="flex justify-end gap-2 pt-1">
            <button
              type="button"
              onClick={onClose}
              className="rounded-lg px-3 py-1.5 text-[11.5px] font-medium text-zinc-400 hover:bg-white/[0.06] hover:text-zinc-200"
            >
              Cancelar
            </button>
            <button
              type="submit"
              className="rounded-lg bg-sky-500 px-3 py-1.5 text-[11.5px] font-semibold text-slate-950 transition hover:bg-sky-400"
            >
              Guardar cuota
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
