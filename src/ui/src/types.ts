export interface PaceInfo {
  status: 'surplus' | 'on_track' | 'fast' | 'critical' | 'renewed' | 'unknown';
  label: string;
  cycleRemainingPercent?: number | null;
  deltaPercent?: number | null;
}

export interface QuotaWindow {
  id: string;
  label: string;
  usedPercent: number;
  remainingPercent: number;
  windowDurationMins?: number | null;
  resetsAtUnix?: number | null;
  pace: PaceInfo;
}

export interface LocalActivity {
  tokensLast5h: number;
  tokensLast7d: number;
  turnsLast5h: number;
  turnsLast7d: number;
  lastActiveUnix?: number | null;
  recentModels: string[];
}

export interface ProviderSnapshot {
  providerId: 'codex' | 'claude' | 'antigravity' | string;
  displayName: string;
  accentColor: string;
  planType?: string | null;
  status: 'ok' | 'stale' | 'passive_only' | 'setup_needed' | 'error';
  source: string;
  sourceLabel: string;
  statusMessage?: string | null;
  officialUsageUrl: string;
  fetchedAtUnix: number;
  primaryWindow?: QuotaWindow | null;
  secondaryWindow?: QuotaWindow | null;
  extraWindows: QuotaWindow[];
  resetCreditsAvailable?: number | null;
  activity?: LocalActivity | null;
  setupHint?: string | null;
  setupCommand?: string | null;
  cliPath?: string | null;
  lastError?: string | null;
}

export interface AppSettings {
  autoStart: boolean;
  showMiniPill: boolean;
  enableNotifications: boolean;
  lowQuotaThresholdPercent: number;
  recoveryNotifyBelowPercent: number;
  ingestPort: number;
  ingestToken: string;
  hotkey: string;
  customCodexPath?: string | null;
  customAgyPath?: string | null;
}

export interface AppStatePayload {
  providers: ProviderSnapshot[];
  settings: AppSettings;
  recommendedProviderId?: string | null;
  recommendationReason?: string | null;
  claudeHookInstalled: boolean;
  browserExtensionPath: string;
  updatedAtUnix: number;
  isRefreshing: boolean;
}

export interface ManualIngestInput {
  provider: string;
  source: string;
  planType?: string;
  primary?: {
    id: string;
    label: string;
    remainingPercent: number;
    windowDurationMins: number;
    resetsAtUnix?: number;
  };
  secondary?: {
    id: string;
    label: string;
    remainingPercent: number;
    windowDurationMins: number;
    resetsAtUnix?: number;
  };
}

export interface ToastMessage {
  ok: boolean;
  message: string;
}
