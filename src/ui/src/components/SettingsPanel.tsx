import {
  ArrowLeft,
  CheckCircle2,
  Copy,
  FolderOpen,
  Globe,
  PlugZap,
  Power,
  Terminal,
} from 'lucide-react';
import type { AppSettings, AppStatePayload } from '../types';

interface SettingsPanelProps {
  state: AppStatePayload;
  onBack: () => void;
  onUpdateSettings: (patch: Partial<AppSettings>) => void;
  onToggleClaudeHook: (enable: boolean) => void;
  onCopy: (text: string, label: string) => void;
  onOpenFolder: (which: 'data' | 'extension') => void;
  onQuit: () => void;
}

const AGY_INSTALL_CMD =
  'Set-ExecutionPolicy RemoteSigned -Scope CurrentUser; iwr -useb https://antigravity.google/cli/install.ps1 | iex';

export function SettingsPanel({
  state,
  onBack,
  onUpdateSettings,
  onToggleClaudeHook,
  onCopy,
  onOpenFolder,
  onQuit,
}: SettingsPanelProps) {
  const { settings } = state;

  return (
    <div className="space-y-3">
      <button
        type="button"
        onClick={onBack}
        className="inline-flex items-center gap-1.5 text-[12px] font-medium text-zinc-400 transition hover:text-zinc-100"
      >
        <ArrowLeft className="h-3.5 w-3.5" />
        Volver a cuotas
      </button>

      {/* General toggles */}
      <div className="rounded-xl border border-white/[0.07] bg-[#141821] p-3.5 space-y-3">
        <h2 className="text-[12px] font-semibold uppercase tracking-wider text-zinc-400">
          Comportamiento
        </h2>

        <ToggleRow
          label="Iniciar con Windows"
          description="Arranca minimizado en la bandeja del sistema."
          checked={settings.autoStart}
          onChange={(v) => onUpdateSettings({ autoStart: v })}
        />

        <ToggleRow
          label="Mini-Pill flotante"
          description="Pequeña barra arrastrable siempre visible con los 3 %."
          checked={settings.showMiniPill}
          onChange={(v) => onUpdateSettings({ showMiniPill: v })}
        />

        <ToggleRow
          label="Alertas selectivas"
          description={`Aviso solo si un proveedor baja del ${settings.lowQuotaThresholdPercent}% o se renueva.`}
          checked={settings.enableNotifications}
          onChange={(v) => onUpdateSettings({ enableNotifications: v })}
        />
      </div>

      {/* Claude statusLine Hook */}
      <div className="rounded-xl border border-white/[0.07] bg-[#141821] p-3.5">
        <div className="flex items-center justify-between gap-2">
          <div className="flex items-center gap-2">
            <PlugZap className="h-4 w-4 text-amber-400" />
            <span className="text-[12.5px] font-semibold text-zinc-100">
              Hook Claude Code (statusLine)
            </span>
          </div>
          {state.claudeHookInstalled && (
            <span className="inline-flex items-center gap-1 rounded-md bg-emerald-500/15 px-1.5 py-0.5 text-[10px] font-medium text-emerald-300">
              <CheckCircle2 className="h-3 w-3" />
              Activo
            </span>
          )}
        </div>
        <p className="mt-1 text-[11px] leading-relaxed text-zinc-400">
          Recibe <code className="text-zinc-300">rate_limits</code> oficiales en cada turno de Claude CLI con coste de red 0. Preserva tu configuración existente.
        </p>
        <div className="mt-2.5">
          <button
            type="button"
            onClick={() => onToggleClaudeHook(!state.claudeHookInstalled)}
            className={`rounded-lg px-3 py-1.5 text-[11.5px] font-medium transition ${
              state.claudeHookInstalled
                ? 'bg-rose-500/15 text-rose-300 ring-1 ring-rose-500/30 hover:bg-rose-500/25'
                : 'bg-amber-500/15 text-amber-300 ring-1 ring-amber-500/30 hover:bg-amber-500/25'
            }`}
          >
            {state.claudeHookInstalled ? 'Desactivar hook y restaurar' : 'Activar hook statusLine'}
          </button>
        </div>
      </div>

      {/* Passive Browser Bridge */}
      <div className="rounded-xl border border-white/[0.07] bg-[#141821] p-3.5">
        <div className="flex items-center gap-2">
          <Globe className="h-4 w-4 text-sky-400" />
          <span className="text-[12.5px] font-semibold text-zinc-100">
            Puente pasivo de navegador
          </span>
        </div>
        <p className="mt-1 text-[11px] leading-relaxed text-zinc-400">
          Ideal cuando usas Claude desde T3 Code: carga la extensión en Edge/Chrome y cada vez que abras <code className="text-zinc-300">claude.ai/settings/usage</code> sincroniza aquí al instante (sin polling).
        </p>

        <div className="mt-2.5 flex flex-wrap gap-1.5">
          <button
            type="button"
            onClick={() =>
              onCopy(settings.ingestToken, 'Token local copiado. Pégalo en el popup de la extensión.')
            }
            className="inline-flex items-center gap-1.5 rounded-lg bg-white/[0.07] px-2.5 py-1.5 text-[11px] font-medium text-zinc-200 transition hover:bg-white/[0.13]"
          >
            <Copy className="h-3 w-3" />
            Copiar token local
          </button>

          <button
            type="button"
            onClick={() => onOpenFolder('extension')}
            className="inline-flex items-center gap-1.5 rounded-lg bg-white/[0.07] px-2.5 py-1.5 text-[11px] font-medium text-zinc-200 transition hover:bg-white/[0.13]"
          >
            <FolderOpen className="h-3 w-3" />
            Abrir carpeta extensión
          </button>
        </div>
        <p className="mt-2 text-[10.5px] text-zinc-500">
          Endpoint local: <code className="text-zinc-400">http://127.0.0.1:{settings.ingestPort}/ingest</code>
        </p>
      </div>

      {/* Antigravity CLI */}
      <div className="rounded-xl border border-white/[0.07] bg-[#141821] p-3.5">
        <div className="flex items-center gap-2">
          <Terminal className="h-4 w-4 text-sky-400" />
          <span className="text-[12.5px] font-semibold text-zinc-100">
            CLI oficial Antigravity (agy)
          </span>
        </div>
        <p className="mt-1 text-[11px] leading-relaxed text-zinc-400">
          Consume Station consulta <code className="text-zinc-300">agy usage --json</code> (0 tokens, caché ≥10m). Si aún no lo tienes, instálalo con el script oficial:
        </p>
        <button
          type="button"
          onClick={() => onCopy(AGY_INSTALL_CMD, 'Comando oficial de instalación de agy copiado.')}
          className="mt-2 inline-flex items-center gap-1.5 rounded-lg bg-sky-500/15 px-2.5 py-1.5 text-[11px] font-medium text-sky-300 ring-1 ring-sky-500/30 transition hover:bg-sky-500/25"
        >
          <Copy className="h-3 w-3" />
          Copiar instalador PowerShell
        </button>
      </div>

      {/* Footer actions */}
      <div className="flex items-center justify-between pt-1">
        <button
          type="button"
          onClick={() => onOpenFolder('data')}
          className="inline-flex items-center gap-1.5 rounded-lg px-2.5 py-1.5 text-[11.5px] text-zinc-400 transition hover:bg-white/[0.06] hover:text-zinc-200"
        >
          <FolderOpen className="h-3.5 w-3.5" />
          Carpeta de datos
        </button>

        <button
          type="button"
          onClick={onQuit}
          className="inline-flex items-center gap-1.5 rounded-lg px-2.5 py-1.5 text-[11.5px] text-rose-400 transition hover:bg-rose-500/15"
        >
          <Power className="h-3.5 w-3.5" />
          Salir
        </button>
      </div>
    </div>
  );
}

function ToggleRow({
  label,
  description,
  checked,
  onChange,
}: {
  label: string;
  description: string;
  checked: boolean;
  onChange: (value: boolean) => void;
}) {
  return (
    <label className="flex cursor-pointer items-center justify-between gap-3">
      <div>
        <div className="text-[12px] font-medium text-zinc-200">{label}</div>
        <div className="text-[10.5px] text-zinc-500">{description}</div>
      </div>
      <button
        type="button"
        role="switch"
        aria-checked={checked}
        onClick={() => onChange(!checked)}
        className={`relative inline-flex h-5 w-9 shrink-0 items-center rounded-full transition ${
          checked ? 'bg-emerald-500' : 'bg-white/15'
        }`}
      >
        <span
          className={`inline-block h-3.5 w-3.5 transform rounded-full bg-white transition ${
            checked ? 'translate-x-[18px]' : 'translate-x-[3px]'
          }`}
        />
      </button>
    </label>
  );
}
