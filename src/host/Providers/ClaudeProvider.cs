using System.Text.Json;
using ConsumeStation.Models;
using ConsumeStation.Services;

namespace ConsumeStation.Providers;

public sealed class ClaudeProvider : IQuotaProvider
{
    private readonly StateStore _store;
    private readonly ClaudeHookManager _hookManager;
    private readonly string _claudeHome;

    public string ProviderId => ProviderIds.Claude;
    public string DisplayName => "Claude Code";
    public string AccentColor => "#f59e0b"; // Amber / Claude terracotta
    public string OfficialUsageUrl => "https://claude.ai/settings/usage";

    public ClaudeProvider(StateStore store, ClaudeHookManager hookManager, string? claudeHome = null)
    {
        _store = store;
        _hookManager = hookManager;
        _claudeHome = claudeHome ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".claude");
    }

    public Task<ProviderSnapshot> FetchAsync(
        AppSettings settings,
        ProviderSnapshot? previous,
        bool force,
        CancellationToken ct)
    {
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var activity = ScanLocalProjectActivity(nowUnix);
        var ingest = _store.ReadIngestFile(ProviderId);
        var hookInstalled = _hookManager.IsInstalled();

        if (ingest is not null && (ingest.Primary is not null || ingest.Secondary is not null))
        {
            var (primary, secondary, extra) = ProviderIngestHelper.ParseIngestWindows(ingest, nowUnix);
            var fetchedAt = ingest.FetchedAtUnix ?? nowUnix;
            var ageSecs = Math.Max(0, nowUnix - fetchedAt);
            var isStale = ageSecs > 21600 || (primary?.Pace.Status == "renewed");

            var snap = new ProviderSnapshot
            {
                ProviderId = ProviderId,
                DisplayName = DisplayName,
                AccentColor = AccentColor,
                PlanType = ingest.PlanType ?? "Pro / Max",
                Status = isStale ? "stale" : "ok",
                Source = ingest.Source,
                SourceLabel = ProviderIngestHelper.SourceLabelFor(ingest.Source),
                StatusMessage = primary?.Pace.Status == "renewed"
                    ? "Ciclo vencido · se confirmará en el próximo uso o al abrir claude.ai/settings/usage."
                    : null,
                OfficialUsageUrl = OfficialUsageUrl,
                FetchedAtUnix = fetchedAt,
                PrimaryWindow = primary,
                SecondaryWindow = secondary,
                ExtraWindows = extra,
                Activity = activity
            };

            return Task.FromResult(snap);
        }

        var hasActivity = activity.TurnsLast7d > 0;
        var hint = hookInstalled
            ? "Hook statusLine activo. Desde T3 Code, instala el puente de navegador y abre claude.ai/settings/usage para ver el % exacto al instante."
            : "Activa el hook statusLine (1 clic en Ajustes) para CLI o usa el puente de navegador en claude.ai/settings/usage cuando trabajes desde T3 Code.";

        return Task.FromResult(new ProviderSnapshot
        {
            ProviderId = ProviderId,
            DisplayName = DisplayName,
            AccentColor = AccentColor,
            Status = hasActivity ? "passive_only" : "setup_needed",
            Source = hasActivity ? "passive_activity" : "none",
            SourceLabel = hasActivity ? "Actividad local (T3/CLI)" : "Pendiente de sync",
            StatusMessage = hasActivity
                ? "Detectada actividad local sin % de cuota aún. Sincroniza con el puente web o el hook statusLine."
                : "Sin datos de cuota aún. Abre claude.ai/settings/usage con el puente o activa el hook.",
            OfficialUsageUrl = OfficialUsageUrl,
            FetchedAtUnix = nowUnix,
            Activity = activity,
            SetupHint = hint
        });
    }

    public LocalActivity ScanLocalProjectActivity(long nowUnix)
    {
        var projectsDir = Path.Combine(_claudeHome, "projects");
        if (!Directory.Exists(projectsDir))
        {
            return new LocalActivity();
        }

        long tokens5h = 0, tokens7d = 0;
        int turns5h = 0, turns7d = 0;
        long? lastActive = null;
        var models = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var cutoff7d = DateTime.UtcNow.AddDays(-7);
        var cutoff5hUnix = nowUnix - 18000;
        var cutoff7dUnix = nowUnix - 604800;

        try
        {
            var files = new DirectoryInfo(projectsDir)
                .EnumerateFiles("*.jsonl", SearchOption.AllDirectories)
                .Where(f => f.LastWriteTimeUtc >= cutoff7d)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Take(40);

            foreach (var file in files)
            {
                // Deduplicate streaming chunks by message.id when present.
                var seenMessages = new HashSet<string>(StringComparer.Ordinal);
                foreach (var line in ReadLinesShared(file.FullName))
                {
                    if (!line.Contains("\"usage\"", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    try
                    {
                        using var doc = JsonDocument.Parse(line);
                        if (!doc.RootElement.TryGetProperty("timestamp", out var tsProp) ||
                            !DateTimeOffset.TryParse(tsProp.GetString(), out var ts))
                        {
                            continue;
                        }

                        var unix = ts.ToUnixTimeSeconds();
                        if (unix < cutoff7dUnix)
                        {
                            continue;
                        }

                        if (!doc.RootElement.TryGetProperty("message", out var msg) ||
                            msg.ValueKind != JsonValueKind.Object ||
                            !msg.TryGetProperty("usage", out var usage) ||
                            usage.ValueKind != JsonValueKind.Object)
                        {
                            continue;
                        }

                        if (msg.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.String)
                        {
                            var msgId = idProp.GetString();
                            if (!string.IsNullOrEmpty(msgId) && !seenMessages.Add(msgId))
                            {
                                continue;
                            }
                        }

                        if (msg.TryGetProperty("model", out var modelProp) && modelProp.ValueKind == JsonValueKind.String)
                        {
                            var m = modelProp.GetString();
                            if (!string.IsNullOrWhiteSpace(m) && models.Count < 4)
                            {
                                models.Add(m);
                            }
                        }

                        var input = TryReadLong(usage, "input_tokens") ?? 0;
                        var cacheCreate = TryReadLong(usage, "cache_creation_input_tokens") ?? 0;
                        var output = TryReadLong(usage, "output_tokens") ?? 0;
                        var billedTokens = input + cacheCreate + output;

                        tokens7d += billedTokens;
                        turns7d++;

                        if (unix >= cutoff5hUnix)
                        {
                            tokens5h += billedTokens;
                            turns5h++;
                        }

                        if (!lastActive.HasValue || unix > lastActive.Value)
                        {
                            lastActive = unix;
                        }
                    }
                    catch
                    {
                        // Ignore malformed JSONL lines.
                    }
                }
            }
        }
        catch
        {
            // Ignore filesystem errors.
        }

        return new LocalActivity
        {
            TokensLast5h = tokens5h,
            TokensLast7d = tokens7d,
            TurnsLast5h = turns5h,
            TurnsLast7d = turns7d,
            LastActiveUnix = lastActive,
            RecentModels = models.ToList()
        };
    }

    private static IEnumerable<string> ReadLinesShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var sr = new StreamReader(fs);
        while (sr.ReadLine() is { } line)
        {
            yield return line;
        }
    }

    private static long? TryReadLong(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt64() : null;
}
