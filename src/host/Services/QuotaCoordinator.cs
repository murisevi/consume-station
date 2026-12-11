using ConsumeStation.Models;
using ConsumeStation.Providers;

namespace ConsumeStation.Services;

public sealed record QuotaNotification(string Title, string Body, bool IsUrgent);

public sealed class QuotaCoordinator : IDisposable
{
    private readonly StateStore _store;
    private readonly ClaudeHookManager _hookManager;
    private readonly List<IQuotaProvider> _providers;
    private readonly Dictionary<string, ProviderSnapshot> _snapshots = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _notifiedLowCycles = new(StringComparer.Ordinal);
    private readonly HashSet<string> _wasLowProviders = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    private AppSettings _settings;
    private LocalIngestServer? _ingestServer;
    private FileSystemWatcher? _ingestWatcher;
    private System.Threading.Timer? _periodicTimer;
    private System.Threading.Timer? _debounceWatcherTimer;
    private bool _isRefreshing;

    public string BrowserExtensionPath { get; }

    public event Action<AppStatePayload>? StateChanged;
    public event Action<QuotaNotification>? NotificationRaised;

    public QuotaCoordinator(
        StateStore store,
        ClaudeHookManager hookManager,
        IEnumerable<IQuotaProvider> providers,
        string browserExtensionPath)
    {
        _store = store;
        _hookManager = hookManager;
        _providers = providers.ToList();
        BrowserExtensionPath = browserExtensionPath;
        _settings = _store.LoadSettings();

        // Sync AutoStart setting with actual registry state on startup.
        _settings.AutoStart = AutoStartManager.IsEnabled();

        // Hydrate cached snapshots immediately so UI has instant data on boot.
        var persisted = _store.LoadState();
        foreach (var (key, snap) in persisted.Snapshots)
        {
            _snapshots[key] = snap;
        }
    }

    public AppSettings Settings => _settings;

    public void Start()
    {
        _ingestServer = new LocalIngestServer(
            _store,
            _settings.IngestPort,
            () => _settings.IngestToken,
            async _ => await RefreshAsync(force: false));
        _ingestServer.Start();

        try
        {
            _ingestWatcher = new FileSystemWatcher(_store.IngestDir, "*.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.CreationTime,
                EnableRaisingEvents = true
            };
            _ingestWatcher.Changed += OnIngestFileEvent;
            _ingestWatcher.Created += OnIngestFileEvent;
            _ingestWatcher.Renamed += OnIngestFileEvent;
        }
        catch
        {
            // Ignore watcher initialization failure; periodic timer still picks up files.
        }

        // Tick every 60s: recalculates local pace/countdowns (0 network) and queries providers whose TTL expired.
        _periodicTimer = new System.Threading.Timer(
            _ => _ = RefreshAsync(force: false),
            null,
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(60));
    }

    private void OnIngestFileEvent(object sender, FileSystemEventArgs e)
    {
        _debounceWatcherTimer?.Dispose();
        _debounceWatcherTimer = new System.Threading.Timer(
            _ => _ = RefreshAsync(force: false),
            null,
            TimeSpan.FromMilliseconds(300),
            Timeout.InfiniteTimeSpan);
    }

    public List<ProviderSnapshot> GetProviderSnapshots(long nowUnix)
    {
        lock (_snapshots)
        {
            return _providers.Select(p =>
            {
                if (_snapshots.TryGetValue(p.ProviderId, out var existing))
                {
                    return PaceCalculator.RecalculateSnapshotPace(existing, nowUnix);
                }

                return new ProviderSnapshot
                {
                    ProviderId = p.ProviderId,
                    DisplayName = p.DisplayName,
                    AccentColor = p.AccentColor,
                    OfficialUsageUrl = p.OfficialUsageUrl,
                    Status = "setup_needed",
                    Source = "none",
                    SourceLabel = "Cargando...",
                    FetchedAtUnix = nowUnix
                };
            }).ToList();
        }
    }

    public AppStatePayload GetCurrentState()
    {
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var ordered = GetProviderSnapshots(nowUnix);
        var (recId, recReason) = PaceCalculator.RecommendBestProvider(ordered, nowUnix);

        return new AppStatePayload
        {
            Providers = ordered,
            Settings = _settings,
            RecommendedProviderId = recId,
            RecommendationReason = recReason,
            ClaudeHookInstalled = _hookManager.IsInstalled(),
            BrowserExtensionPath = BrowserExtensionPath,
            UpdatedAtUnix = nowUnix,
            IsRefreshing = _isRefreshing
        };
    }

    public async Task RefreshAsync(bool force, CancellationToken ct = default)
    {
        if (!await _refreshLock.WaitAsync(0, ct))
        {
            return;
        }

        try
        {
            _isRefreshing = true;
            EmitState();

            var tasks = _providers.Select(provider => Task.Run(async () =>
            {
                ProviderSnapshot? previous;
                lock (_snapshots)
                {
                    _snapshots.TryGetValue(provider.ProviderId, out previous);
                }

                try
                {
                    var next = await provider.FetchAsync(_settings, previous, force, ct);
                    return (provider.ProviderId, Snapshot: next);
                }
                catch (Exception ex)
                {
                    var fallback = (previous ?? new ProviderSnapshot
                    {
                        ProviderId = provider.ProviderId,
                        DisplayName = provider.DisplayName,
                        AccentColor = provider.AccentColor,
                        OfficialUsageUrl = provider.OfficialUsageUrl,
                        FetchedAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                    }) with
                    {
                        Status = previous?.PrimaryWindow is not null ? "stale" : "error",
                        LastError = ex.Message
                    };
                    return (provider.ProviderId, Snapshot: fallback);
                }
            }, ct));

            var results = await Task.WhenAll(tasks);

            lock (_snapshots)
            {
                foreach (var (id, snapshot) in results)
                {
                    _snapshots.TryGetValue(id, out var prev);
                    _snapshots[id] = snapshot;
                    EvaluateNotifications(prev, snapshot);
                }

                _store.SaveState(new PersistedState
                {
                    Snapshots = new Dictionary<string, ProviderSnapshot>(_snapshots),
                    SavedAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                });
            }
        }
        finally
        {
            _isRefreshing = false;
            _refreshLock.Release();
            EmitState();
        }
    }

    public async Task SubmitManualSnapshotAsync(IngestPayload payload)
    {
        _store.WriteIngestFile(payload with { Source = string.IsNullOrWhiteSpace(payload.Source) ? "manual" : payload.Source });
        await RefreshAsync(force: false);
    }

    public (bool Ok, string Message) ToggleClaudeHook(bool enable)
    {
        var result = enable ? _hookManager.Install() : _hookManager.Uninstall();
        _ = RefreshAsync(force: false);
        return result;
    }

    public void UpdateSettings(Action<AppSettings> mutate)
    {
        mutate(_settings);
        AutoStartManager.SetEnabled(_settings.AutoStart);
        _store.SaveSettings(_settings);
        EmitState();
    }

    private void EvaluateNotifications(ProviderSnapshot? prev, ProviderSnapshot next)
    {
        if (!_settings.EnableNotifications || next.PrimaryWindow is null)
        {
            return;
        }

        var rem = next.PrimaryWindow.RemainingPercent;
        var cycleKey = $"{next.ProviderId}:{next.PrimaryWindow.ResetsAtUnix ?? 0}";

        // Track providers that dipped below recovery threshold (default 30%).
        if (rem < _settings.RecoveryNotifyBelowPercent && next.PrimaryWindow.Pace.Status != "renewed")
        {
            _wasLowProviders.Add(next.ProviderId);
        }

        // Alert 1: Crossed below critical threshold (default 15%).
        if (rem <= _settings.LowQuotaThresholdPercent &&
            next.PrimaryWindow.Pace.Status != "renewed" &&
            _notifiedLowCycles.Add(cycleKey))
        {
            NotificationRaised?.Invoke(new QuotaNotification(
                $"{next.DisplayName}: cuota baja ({rem:0}%)",
                $"Te queda {rem:0}% en {next.PrimaryWindow.Label}. Considera cambiar de modelo.",
                IsUrgent: true));
        }

        // Alert 2: Recovered back to fresh after being low (<30%).
        var recoveredByReset = next.PrimaryWindow.Pace.Status == "renewed" &&
                               prev?.PrimaryWindow?.Pace.Status != "renewed";
        var recoveredByFreshValue = rem >= 95.0 && prev?.PrimaryWindow is { RemainingPercent: < 30.0 };

        if (_wasLowProviders.Contains(next.ProviderId) && (recoveredByReset || recoveredByFreshValue))
        {
            _wasLowProviders.Remove(next.ProviderId);
            NotificationRaised?.Invoke(new QuotaNotification(
                $"{next.DisplayName} renovado",
                $"Tu cuota de {next.DisplayName} vuelve a estar disponible.",
                IsUrgent: false));
        }
    }

    private void EmitState()
    {
        StateChanged?.Invoke(GetCurrentState());
    }

    public void Dispose()
    {
        _periodicTimer?.Dispose();
        _debounceWatcherTimer?.Dispose();
        _ingestWatcher?.Dispose();
        _ingestServer?.Dispose();
        _refreshLock.Dispose();
    }
}
