import { useEffect, useState } from 'react';
import { createPreviewState, hostActions, isWebViewHost, subscribeHostMessages } from './bridge';
import { Header } from './components/Header';
import { ManualSyncModal } from './components/ManualSyncModal';
import { ProviderCard } from './components/ProviderCard';
import { ResetTimeline } from './components/ResetTimeline';
import { SettingsPanel } from './components/SettingsPanel';
import type { AppStatePayload, ProviderSnapshot, ToastMessage } from './types';

export function App() {
  const [state, setState] = useState<AppStatePayload>(() => createPreviewState());
  const [view, setView] = useState<'quotas' | 'timeline' | 'settings'>('quotas');
  const [manualProvider, setManualProvider] = useState<ProviderSnapshot | null>(null);
  const [toast, setToast] = useState<ToastMessage | null>(null);
  const [nowUnix, setNowUnix] = useState<number>(() => Math.floor(Date.now() / 1000));

  // Local 15-second clock tick for smooth live reset countdowns (0 network calls).
  useEffect(() => {
    const id = window.setInterval(() => {
      setNowUnix(Math.floor(Date.now() / 1000));
    }, 15_000);
    return () => window.clearInterval(id);
  }, []);

  // Subscribe to WebView2 host state pushes.
  useEffect(() => {
    if (!isWebViewHost()) return;
    const unsub = subscribeHostMessages(
      (nextState) => {
        setState(nextState);
        setNowUnix(Math.floor(Date.now() / 1000));
      },
      (msg) => setToast(msg)
    );
    hostActions.ready();
    return unsub;
  }, []);

  // Auto-dismiss toast.
  useEffect(() => {
    if (!toast) return;
    const t = window.setTimeout(() => setToast(null), 3500);
    return () => window.clearTimeout(t);
  }, [toast]);

  // Escape closes modal or hides flyout.
  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        if (manualProvider) {
          setManualProvider(null);
        } else if (view === 'settings') {
          setView('quotas');
        } else {
          hostActions.hide();
        }
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [manualProvider, view]);

  return (
    <div className="flex h-full w-full flex-col bg-[#0d0f14] text-zinc-100">
      <Header
        state={state}
        view={view}
        onViewChange={setView}
        onRefresh={hostActions.refresh}
        onToggleMiniPill={() =>
          hostActions.updateSettings({ showMiniPill: !state.settings.showMiniPill })
        }
      />

      <main className="thin-scroll flex-1 overflow-y-auto px-3.5 py-3">
        {view === 'quotas' && (
          <div className="space-y-2.5">
            {state.providers.map((provider) => (
              <ProviderCard
                key={provider.providerId}
                provider={provider}
                isRecommended={state.recommendedProviderId === provider.providerId}
                claudeHookInstalled={state.claudeHookInstalled}
                nowUnix={nowUnix}
                onOpenUrl={hostActions.openUrl}
                onCopyCommand={(cmd, label) => {
                  hostActions.copyText(cmd, label);
                  if (!isWebViewHost()) setToast({ ok: true, message: label });
                }}
                onToggleClaudeHook={hostActions.toggleClaudeHook}
                onLaunchAgyLogin={hostActions.launchAgyLogin}
                onManualSync={setManualProvider}
              />
            ))}
          </div>
        )}

        {view === 'timeline' && (
          <ResetTimeline providers={state.providers} nowUnix={nowUnix} />
        )}

        {view === 'settings' && (
          <SettingsPanel
            state={state}
            onBack={() => setView('quotas')}
            onUpdateSettings={hostActions.updateSettings}
            onToggleClaudeHook={hostActions.toggleClaudeHook}
            onCopy={(text, label) => {
              hostActions.copyText(text, label);
              if (!isWebViewHost()) setToast({ ok: true, message: label });
            }}
            onOpenFolder={hostActions.openFolder}
            onQuit={hostActions.quit}
          />
        )}
      </main>

      {manualProvider && (
        <ManualSyncModal
          provider={manualProvider}
          onClose={() => setManualProvider(null)}
          onSubmit={hostActions.submitManual}
        />
      )}

      {toast && (
        <div
          className={`pointer-events-none fixed right-3 bottom-3 left-3 z-50 rounded-lg border px-3 py-2 text-[11.5px] shadow-xl backdrop-blur-md ${
            toast.ok
              ? 'border-emerald-500/30 bg-emerald-950/90 text-emerald-200'
              : 'border-rose-500/30 bg-rose-950/90 text-rose-200'
          }`}
        >
          {toast.message}
        </div>
      )}
    </div>
  );
}

export default App;
