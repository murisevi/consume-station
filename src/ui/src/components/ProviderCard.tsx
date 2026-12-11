import {
  Activity,
  Clock,
  Copy,
  ExternalLink,
  PlugZap,
  SlidersHorizontal,
  Sparkles,
  Terminal,
} from 'lucide-react';
import type { ProviderSnapshot } from '../types';
import {
  formatCountdown,
  formatExactResetTime,
  formatRelativeAge,
  formatTokens,
  getQuotaTone,
} from '../utils/format';

interface ProviderCardProps {
  provider: ProviderSnapshot;
  isRecommended: boolean;
  claudeHookInstalled: boolean;
  nowUnix: number;
  onOpenUrl: (url: string) => void;
  onCopyCommand: (cmd: string, label: string) => void;
  onToggleClaudeHook: (enable: boolean) => void;
  onLaunchAgyLogin: () => void;
  onManualSync: (provider: ProviderSnapshot) => void;
}

export function ProviderCard({
  provider,
  isRecommended,
  claudeHookInstalled,
  nowUnix,
  onOpenUrl,
  onCopyCommand,
  onToggleClaudeHook,
  onLaunchAgyLogin,
  onManualSync,
}: ProviderCardProps) {
  const primary = provider.primaryWindow;
  const secondary = provider.secondaryWindow;
  const isRenewed = primary?.pace.status === 'renewed';
  const primaryRem = primary ? (isRenewed ? 100 : primary.remainingPercent) : null;
  const primaryTone = primaryRem !== null ? getQuotaTone(primaryRem, primary?.pace.status) : null;

  return (
    <section
      className={`rounded-xl border p-3.5 transition ${
        isRecommended
          ? 'border-emerald-500/30 bg-[#151a24] shadow-[0_0_0_1px_rgba(16,185,129,0.08)]'
          : 'border-white/[0.07] bg-[#141821]'
      }`}
    >
      {/* Card Header */}
      <div className="flex items-start justify-between gap-2">
        <div className="min-w-0">
          <div className="flex items-center gap-2">
            <span
              className="h-2.5 w-2.5 shrink-0 rounded-full"
              style={{ backgroundColor: provider.accentColor }}
            />
            <h2 className="truncate text-[13.5px] font-semibold text-zinc-100">
              {provider.displayName}
            </h2>
            {provider.planType && (
              <span className="rounded-md bg-white/[0.06] px-1.5 py-0.5 text-[10px] font-medium text-zinc-300">
                {provider.planType}
              </span>
            )}
            {isRecommended && (
              <span className="inline-flex items-center gap-0.5 rounded-md bg-emerald-500/15 px-1.5 py-0.5 text-[10px] font-medium text-emerald-300">
                <Sparkles className="h-2.5 w-2.5" />
                Top
              </span>
            )}
          </div>
          <p className="mt-0.5 text-[11px] text-zinc-400">
            {provider.sourceLabel}
            {provider.fetchedAtUnix > 0 && primary && (
              <span> · {formatRelativeAge(provider.fetchedAtUnix, nowUnix)}</span>
            )}
          </p>
        </div>

        {/* Big Remaining Percentage */}
        <div className="text-right shrink-0">
          {primaryRem !== null ? (
            <div className={`text-[22px] leading-none font-bold tabular-nums ${primaryTone?.text ?? 'text-zinc-100'}`}>
              {Math.round(primaryRem)}
              <span className="text-[12px] font-semibold opacity-75">%</span>
            </div>
          ) : (
            <div className="text-[18px] leading-none font-semibold text-zinc-500 tabular-nums">--</div>
          )}
          <div className="mt-1 text-[10px] text-zinc-500">
            {primary ? 'restante' : 'sin % aún'}
          </div>
        </div>
      </div>

      {/* Primary Window Bar */}
      {primary && primaryTone && (
        <div className="mt-3">
          <div className="flex items-center justify-between text-[11px]">
            <span className="font-medium text-zinc-300">{primary.label}</span>
            <span className="flex items-center gap-1 text-zinc-400 tabular-nums">
              <Clock className="h-3 w-3 text-zinc-500" />
              {formatCountdown(primary.resetsAtUnix, nowUnix)}
              {primary.resetsAtUnix && primary.resetsAtUnix > nowUnix && (
                <span className="text-zinc-500">({formatExactResetTime(primary.resetsAtUnix)})</span>
              )}
            </span>
          </div>

          <div className="mt-1.5 h-2 w-full overflow-hidden rounded-full bg-white/[0.07]">
            <div
              className={`h-full rounded-full transition-all duration-500 ${primaryTone.bar}`}
              style={{ width: `${Math.max(2, Math.min(100, primaryRem ?? 0))}%` }}
            />
          </div>

          <div className="mt-1.5 flex items-center justify-between gap-2">
            <span
              className={`inline-flex items-center rounded-md border px-1.5 py-0.5 text-[10px] font-medium ${primaryTone.badge}`}
            >
              {primary.pace.label}
            </span>
            {provider.resetCreditsAvailable != null && provider.resetCreditsAvailable > 0 && (
              <span className="text-[10.5px] text-emerald-300/80">
                +{provider.resetCreditsAvailable} reset{provider.resetCreditsAvailable > 1 ? 's' : ''} gratis
              </span>
            )}
          </div>
        </div>
      )}

      {/* Secondary (7d) Window */}
      {secondary && (
        <div className="mt-2.5 rounded-lg bg-black/25 px-2.5 py-2 ring-1 ring-white/[0.05]">
          <div className="flex items-center justify-between text-[11px]">
            <span className="text-zinc-400">{secondary.label}</span>
            <span className="tabular-nums text-zinc-300 font-medium">
              {Math.round(secondary.pace.status === 'renewed' ? 100 : secondary.remainingPercent)}% libre
              <span className="ml-1.5 font-normal text-zinc-500">
                · {formatCountdown(secondary.resetsAtUnix, nowUnix)}
              </span>
            </span>
          </div>
          <div className="mt-1.5 h-1.5 w-full overflow-hidden rounded-full bg-white/[0.06]">
            <div
              className={`h-full rounded-full transition-all duration-500 ${
                getQuotaTone(secondary.remainingPercent, secondary.pace.status).bar
              }`}
              style={{
                width: `${Math.max(
                  2,
                  Math.min(100, secondary.pace.status === 'renewed' ? 100 : secondary.remainingPercent)
                )}%`,
              }}
            />
          </div>
        </div>
      )}

      {/* Extra Windows (e.g., extra Codex model buckets or Antigravity model families) */}
      {provider.extraWindows.length > 0 && (
        <div className="mt-2 space-y-1.5">
          {provider.extraWindows.map((w) => {
            const rem = w.pace.status === 'renewed' ? 100 : w.remainingPercent;
            const tone = getQuotaTone(rem, w.pace.status);
            return (
              <div
                key={w.id}
                className="flex items-center justify-between rounded-md bg-black/20 px-2.5 py-1 text-[11px]"
              >
                <span className="truncate text-zinc-300">{w.label}</span>
                <div className="flex items-center gap-2 shrink-0 tabular-nums">
                  <span className="text-zinc-500">{formatCountdown(w.resetsAtUnix, nowUnix)}</span>
                  <span className={`font-semibold ${tone.text}`}>{Math.round(rem)}%</span>
                </div>
              </div>
            );
          })}
        </div>
      )}

      {/* Passive / Setup State when exact % isn't synced yet */}
      {!primary && (
        <div className="mt-2.5 rounded-lg border border-white/[0.06] bg-black/25 p-2.5">
          {provider.activity && provider.activity.turnsLast7d > 0 && (
            <div className="mb-2 flex flex-wrap items-center gap-x-3 gap-y-1 text-[11px] text-zinc-300">
              <span className="inline-flex items-center gap-1 text-zinc-400">
                <Activity className="h-3 w-3 text-sky-400" />
                Últimos 7d:
              </span>
              {provider.activity.tokensLast7d > 0 && (
                <span className="font-medium tabular-nums">
                  {formatTokens(provider.activity.tokensLast7d)} tok
                </span>
              )}
              <span className="tabular-nums text-zinc-400">
                {provider.activity.turnsLast7d} {provider.providerId === 'antigravity' ? 'sesiones' : 'turnos'}
              </span>
              {provider.activity.recentModels[0] && (
                <span className="rounded bg-white/[0.06] px-1.5 py-0.5 text-[10px] text-zinc-300">
                  {provider.activity.recentModels[0]}
                </span>
              )}
            </div>
          )}

          {provider.statusMessage && (
            <p className="text-[11px] leading-relaxed text-zinc-400">{provider.statusMessage}</p>
          )}

          <div className="mt-2.5 flex flex-wrap items-center gap-1.5">
            {provider.providerId === 'claude' && !claudeHookInstalled && (
              <button
                type="button"
                onClick={() => onToggleClaudeHook(true)}
                className="inline-flex items-center gap-1 rounded-md bg-amber-500/15 px-2 py-1 text-[11px] font-medium text-amber-300 ring-1 ring-amber-500/30 transition hover:bg-amber-500/25"
              >
                <PlugZap className="h-3 w-3" />
                Activar hook CLI
              </button>
            )}

            {provider.providerId === 'antigravity' && provider.cliPath && (
              <button
                type="button"
                onClick={onLaunchAgyLogin}
                className="inline-flex items-center gap-1 rounded-md bg-sky-500/15 px-2 py-1 text-[11px] font-medium text-sky-300 ring-1 ring-sky-500/30 transition hover:bg-sky-500/25"
              >
                <Terminal className="h-3 w-3" />
                Iniciar sesión en agy
              </button>
            )}

            {provider.setupCommand && (
              <button
                type="button"
                onClick={() =>
                  onCopyCommand(
                    provider.setupCommand!,
                    'Comando de instalación copiado. Pégalo en PowerShell.'
                  )
                }
                className="inline-flex items-center gap-1 rounded-md bg-sky-500/15 px-2 py-1 text-[11px] font-medium text-sky-300 ring-1 ring-sky-500/30 transition hover:bg-sky-500/25"
              >
                <Terminal className="h-3 w-3" />
                Copiar instalador
                <Copy className="h-2.5 w-2.5 opacity-70" />
              </button>
            )}

            <button
              type="button"
              onClick={() => onManualSync(provider)}
              className="inline-flex items-center gap-1 rounded-md bg-white/[0.06] px-2 py-1 text-[11px] font-medium text-zinc-200 transition hover:bg-white/[0.12]"
            >
              <SlidersHorizontal className="h-3 w-3" />
              Cargar % manual
            </button>
          </div>
        </div>
      )}

      {/* Footer escape hatches */}
      <div className="mt-2.5 flex items-center justify-between border-t border-white/[0.05] pt-2 text-[11px] text-zinc-500">
        <span className="truncate pr-2">
          {provider.lastError ? (
            <span className="text-amber-400/80" title={provider.lastError}>
              Aviso: {provider.lastError}
            </span>
          ) : provider.activity?.lastActiveUnix ? (
            `Último uso local: ${formatRelativeAge(provider.activity.lastActiveUnix, nowUnix)}`
          ) : (
            'Sin actividad local reciente'
          )}
        </span>

        <div className="flex items-center gap-1 shrink-0">
          <button
            type="button"
            onClick={() => onManualSync(provider)}
            title="Sincronizar cuota manualmente"
            className="rounded px-1.5 py-0.5 text-zinc-400 transition hover:bg-white/[0.07] hover:text-zinc-200"
          >
            <SlidersHorizontal className="h-3 w-3" />
          </button>
          <button
            type="button"
            onClick={() => onOpenUrl(provider.officialUsageUrl)}
            title="Abrir página oficial de uso"
            className="inline-flex items-center gap-1 rounded px-1.5 py-0.5 text-zinc-400 transition hover:bg-white/[0.07] hover:text-zinc-200"
          >
            <span>Web</span>
            <ExternalLink className="h-3 w-3" />
          </button>
        </div>
      </div>
    </section>
  );
}
