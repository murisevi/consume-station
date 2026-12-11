import type { AppSettings, AppStatePayload, ManualIngestInput, ToastMessage } from './types';

declare global {
  interface Window {
    chrome?: {
      webview?: {
        postMessage: (msg: unknown) => void;
        addEventListener: (type: 'message', listener: (ev: { data: unknown }) => void) => void;
        removeEventListener: (type: 'message', listener: (ev: { data: unknown }) => void) => void;
      };
    };
  }
}

export const isWebViewHost = (): boolean => Boolean(window.chrome?.webview);

export function sendToHost(message: Record<string, unknown>): void {
  if (window.chrome?.webview) {
    window.chrome.webview.postMessage(message);
  }
}

export const hostActions = {
  ready: () => sendToHost({ type: 'ready' }),
  refresh: () => sendToHost({ type: 'refresh' }),
  openUrl: (url: string) => {
    if (isWebViewHost()) {
      sendToHost({ type: 'openUrl', url });
    } else {
      window.open(url, '_blank', 'noopener,noreferrer');
    }
  },
  copyText: (text: string, label?: string) => {
    if (isWebViewHost()) {
      sendToHost({ type: 'copyText', text, label });
    } else {
      void navigator.clipboard?.writeText(text);
    }
  },
  toggleClaudeHook: (enable: boolean) => sendToHost({ type: 'toggleClaudeHook', enable }),
  updateSettings: (settings: Partial<AppSettings>) => sendToHost({ type: 'updateSettings', settings }),
  submitManual: (payload: ManualIngestInput) => sendToHost({ type: 'submitManual', payload }),
  openFolder: (which: 'data' | 'extension') => sendToHost({ type: 'openFolder', which }),
  launchAgyLogin: () => sendToHost({ type: 'launchAgyLogin' }),
  hide: () => sendToHost({ type: 'hide' }),
  quit: () => sendToHost({ type: 'quit' }),
};

export function subscribeHostMessages(
  onState: (state: AppStatePayload) => void,
  onToast: (toast: ToastMessage) => void
): () => void {
  const webview = window.chrome?.webview;
  if (!webview) {
    return () => {};
  }

  const handler = (event: { data: unknown }) => {
    const data = typeof event.data === 'string' ? JSON.parse(event.data) : event.data;
    if (!data || typeof data !== 'object') return;
    const msg = data as { type?: string; payload?: AppStatePayload; ok?: boolean; message?: string };
    if (msg.type === 'state' && msg.payload) {
      onState(msg.payload);
    } else if (msg.type === 'toast' && msg.message) {
      onToast({ ok: Boolean(msg.ok), message: msg.message });
    }
  };

  webview.addEventListener('message', handler);
  return () => webview.removeEventListener('message', handler);
}

/** Fallback preview state when opening the React UI directly in Vite outside WebView2 */
export function createPreviewState(): AppStatePayload {
  const now = Math.floor(Date.now() / 1000);
  return {
    recommendedProviderId: 'codex',
    recommendationReason: 'Codex: 96% disponible en ventana actual',
    claudeHookInstalled: false,
    browserExtensionPath: 'extensions/browser-bridge',
    updatedAtUnix: now,
    isRefreshing: false,
    settings: {
      autoStart: false,
      showMiniPill: false,
      enableNotifications: true,
      lowQuotaThresholdPercent: 15,
      recoveryNotifyBelowPercent: 30,
      ingestPort: 47832,
      ingestToken: 'preview-local-token',
      hotkey: 'Alt+Q',
    },
    providers: [
      {
        providerId: 'codex',
        displayName: 'Codex',
        accentColor: '#10b981',
        planType: 'Plus',
        status: 'ok',
        source: 'official_rpc',
        sourceLabel: 'Codex RPC oficial',
        officialUsageUrl: 'https://chatgpt.com/codex/settings/usage',
        fetchedAtUnix: now - 25,
        resetCreditsAvailable: 2,
        primaryWindow: {
          id: 'primary',
          label: 'Ventana 5h',
          usedPercent: 4,
          remainingPercent: 96,
          windowDurationMins: 300,
          resetsAtUnix: now + 8340,
          pace: { status: 'on_track', label: 'Buen ritmo', cycleRemainingPercent: 46.3, deltaPercent: 49.7 },
        },
        secondaryWindow: {
          id: 'secondary',
          label: 'Ventana 7d',
          usedPercent: 1,
          remainingPercent: 99,
          windowDurationMins: 10080,
          resetsAtUnix: now + 595140,
          pace: { status: 'on_track', label: 'Buen ritmo', cycleRemainingPercent: 98.4, deltaPercent: 0.6 },
        },
        extraWindows: [],
        activity: { tokensLast5h: 24500, tokensLast7d: 312000, turnsLast5h: 6, turnsLast7d: 44, lastActiveUnix: now - 300, recentModels: [] },
      },
      {
        providerId: 'claude',
        displayName: 'Claude Code',
        accentColor: '#f59e0b',
        planType: 'Pro / Max',
        status: 'passive_only',
        source: 'passive_activity',
        sourceLabel: 'Actividad local (T3/CLI)',
        statusMessage: 'Detectada actividad local sin % de cuota aún. Sincroniza con el puente web o el hook statusLine.',
        officialUsageUrl: 'https://claude.ai/settings/usage',
        fetchedAtUnix: now,
        extraWindows: [],
        activity: {
          tokensLast5h: 0,
          tokensLast7d: 184200,
          turnsLast5h: 0,
          turnsLast7d: 27,
          lastActiveUnix: now - 140000,
          recentModels: ['claude-opus-5-5'],
        },
        setupHint: 'Activa el hook statusLine o usa el puente de navegador en claude.ai/settings/usage.',
      },
      {
        providerId: 'antigravity',
        displayName: 'Gemini / Antigravity',
        accentColor: '#38bdf8',
        status: 'passive_only',
        source: 'passive_activity',
        sourceLabel: 'Actividad local (T3/App)',
        statusMessage: 'Instala el CLI oficial `agy` para leer la cuota real de Antigravity/Gemini automáticamente.',
        officialUsageUrl: 'https://antigravity.google/docs/cli/reference',
        fetchedAtUnix: now,
        extraWindows: [],
        activity: { tokensLast5h: 0, tokensLast7d: 0, turnsLast5h: 3, turnsLast7d: 11, lastActiveUnix: now - 120, recentModels: [] },
        setupCommand: 'Set-ExecutionPolicy RemoteSigned -Scope CurrentUser; iwr -useb https://antigravity.google/cli/install.ps1 | iex',
      },
    ],
  };
}
