import { Activity, Clock } from 'lucide-react';
import type { ProviderSnapshot, QuotaWindow } from '../types';
import {
  formatCountdown,
  formatExactResetTime,
  formatRelativeAge,
  formatTokens,
  getQuotaTone,
} from '../utils/format';

interface ResetTimelineProps {
  providers: ProviderSnapshot[];
  nowUnix: number;
}

interface TimelineEntry {
  key: string;
  providerName: string;
  accentColor: string;
  window: QuotaWindow;
}

export function ResetTimeline({ providers, nowUnix }: ResetTimelineProps) {
  const entries: TimelineEntry[] = [];

  for (const p of providers) {
    if (p.primaryWindow?.resetsAtUnix) {
      entries.push({
        key: `${p.providerId}-primary`,
        providerName: p.displayName,
        accentColor: p.accentColor,
        window: p.primaryWindow,
      });
    }
    if (p.secondaryWindow?.resetsAtUnix) {
      entries.push({
        key: `${p.providerId}-secondary`,
        providerName: p.displayName,
        accentColor: p.accentColor,
        window: p.secondaryWindow,
      });
    }
    for (const extra of p.extraWindows) {
      if (extra.resetsAtUnix) {
        entries.push({
          key: `${p.providerId}-${extra.id}`,
          providerName: p.displayName,
          accentColor: p.accentColor,
          window: extra,
        });
      }
    }
  }

  entries.sort((a, b) => (a.window.resetsAtUnix ?? 0) - (b.window.resetsAtUnix ?? 0));

  return (
    <div className="space-y-3">
      {/* Chronological Resets */}
      <div className="rounded-xl border border-white/[0.07] bg-[#141821] p-3.5">
        <div className="flex items-center gap-1.5 text-[12px] font-semibold text-zinc-200">
          <Clock className="h-3.5 w-3.5 text-sky-400" />
          Próximas renovaciones
        </div>

        {entries.length === 0 ? (
          <p className="mt-2 text-[11.5px] text-zinc-400">
            Aún no hay horas exactas de renovación registradas. Sincroniza Claude o Antigravity para ver todos tus ciclos aquí.
          </p>
        ) : (
          <div className="mt-2.5 space-y-2">
            {entries.map(({ key, providerName, accentColor, window }) => {
              const rem = window.pace.status === 'renewed' ? 100 : window.remainingPercent;
              const tone = getQuotaTone(rem, window.pace.status);
              return (
                <div
                  key={key}
                  className="flex items-center justify-between rounded-lg bg-black/25 px-2.5 py-2 ring-1 ring-white/[0.05]"
                >
                  <div className="min-w-0">
                    <div className="flex items-center gap-1.5">
                      <span
                        className="h-2 w-2 rounded-full shrink-0"
                        style={{ backgroundColor: accentColor }}
                      />
                      <span className="truncate text-[12px] font-medium text-zinc-200">
                        {providerName}
                      </span>
                      <span className="text-[11px] text-zinc-500">· {window.label}</span>
                    </div>
                    <div className="mt-0.5 text-[10.5px] text-zinc-400">
                      {formatExactResetTime(window.resetsAtUnix)}
                    </div>
                  </div>
                  <div className="text-right shrink-0 tabular-nums">
                    <div className="text-[12px] font-semibold text-zinc-100">
                      {formatCountdown(window.resetsAtUnix, nowUnix)}
                    </div>
                    <div className={`text-[10.5px] font-medium ${tone.text}`}>
                      {Math.round(rem)}% libre
                    </div>
                  </div>
                </div>
              );
            })}
          </div>
        )}
      </div>

      {/* Local Activity Breakdown (Answers "which of the 3 am I using most?") */}
      <div className="rounded-xl border border-white/[0.07] bg-[#141821] p-3.5">
        <div className="flex items-center gap-1.5 text-[12px] font-semibold text-zinc-200">
          <Activity className="h-3.5 w-3.5 text-emerald-400" />
          Actividad local detectada (últimos 7 días)
        </div>
        <p className="mt-1 text-[11px] text-zinc-500">
          Leído pasivamente de tus sesiones locales en disco (0 peticiones de red).
        </p>

        <div className="mt-2.5 space-y-2">
          {providers.map((p) => {
            const act = p.activity;
            return (
              <div
                key={p.providerId}
                className="flex items-center justify-between rounded-lg bg-black/25 px-2.5 py-2 ring-1 ring-white/[0.05]"
              >
                <div className="min-w-0">
                  <div className="flex items-center gap-1.5">
                    <span
                      className="h-2 w-2 rounded-full shrink-0"
                      style={{ backgroundColor: p.accentColor }}
                    />
                    <span className="text-[12px] font-medium text-zinc-200">{p.displayName}</span>
                  </div>
                  <div className="mt-0.5 text-[10.5px] text-zinc-500">
                    {act?.lastActiveUnix
                      ? `Última actividad ${formatRelativeAge(act.lastActiveUnix, nowUnix)}`
                      : 'Sin sesiones recientes'}
                  </div>
                </div>

                <div className="text-right tabular-nums">
                  <div className="text-[12px] font-semibold text-zinc-200">
                    {act && act.tokensLast7d > 0
                      ? `${formatTokens(act.tokensLast7d)} tok`
                      : `${act?.turnsLast7d ?? 0} ${p.providerId === 'antigravity' ? 'ses.' : 'turnos'}`}
                  </div>
                  <div className="text-[10.5px] text-zinc-500">
                    5h: {act?.turnsLast5h ?? 0} {p.providerId === 'antigravity' ? 'ses.' : 'turnos'}
                  </div>
                </div>
              </div>
            );
          })}
        </div>
      </div>
    </div>
  );
}
