using System.Diagnostics;
using System.Text.Json;
using ConsumeStation.Models;
using ConsumeStation.Services;

namespace ConsumeStation.Providers;

public sealed class CodexProvider : IQuotaProvider
{
    private readonly StateStore _store;
    private readonly string _codexHome;
    private DateTimeOffset _lastRpcAttempt = DateTimeOffset.MinValue;
    private int _consecutiveRpcFailures;

    private static readonly TimeSpan AutoRpcTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ManualRpcCooldown = TimeSpan.FromSeconds(15);

    public string ProviderId => ProviderIds.Codex;
    public string DisplayName => "Codex";
    public string AccentColor => "#10b981"; // Emerald
    public string OfficialUsageUrl => "https://chatgpt.com/codex/settings/usage";

    public CodexProvider(StateStore store, string? codexHome = null)
    {
        _store = store;
        _codexHome = codexHome ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".codex");
    }

    public async Task<ProviderSnapshot> FetchAsync(
        AppSettings settings,
        ProviderSnapshot? previous,
        bool force,
        CancellationToken ct)
    {
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var codexPath = FindCodexBinary(settings.CustomCodexPath);
        var activity = ScanLocalActivity(nowUnix);

        // Respect TTL & circuit breaker unless a newer ingest arrived.
        var cooldown = force ? ManualRpcCooldown : AutoRpcTtl;
        if (_consecutiveRpcFailures >= 3 && !force)
        {
            cooldown = TimeSpan.FromMinutes(15);
        }

        var shouldQueryRpc = !string.IsNullOrEmpty(codexPath) &&
                             (DateTimeOffset.UtcNow - _lastRpcAttempt >= cooldown || previous?.PrimaryWindow is null);

        string? rpcError = null;
        if (shouldQueryRpc)
        {
            _lastRpcAttempt = DateTimeOffset.UtcNow;
            var (rpcSnapshot, error) = await QueryAppServerAsync(codexPath!, nowUnix, activity, ct);
            if (rpcSnapshot is not null)
            {
                _consecutiveRpcFailures = 0;
                return rpcSnapshot;
            }

            _consecutiveRpcFailures++;
            rpcError = error;
        }
        else if (previous is not null && previous.Source == "official_rpc" && previous.PrimaryWindow is not null)
        {
            return PaceCalculator.RecalculateSnapshotPace(previous with
            {
                Activity = activity,
                CliPath = codexPath
            }, nowUnix);
        }

        // Layer 2: Check ingest file (browser bridge or manual sync) vs passive session logs, pick freshest.
        var ingest = _store.ReadIngestFile(ProviderId);
        var logSnap = ReadLatestSessionRateLimits(nowUnix, activity, codexPath);

        ProviderSnapshot? ingestSnap = null;
        if (ingest is not null && (ingest.Primary is not null || ingest.Secondary is not null))
        {
            var (p, s, extra) = ProviderIngestHelper.ParseIngestWindows(ingest, nowUnix);
            var fetchedAt = ingest.FetchedAtUnix ?? nowUnix;
            ingestSnap = new ProviderSnapshot
            {
                ProviderId = ProviderId,
                DisplayName = DisplayName,
                AccentColor = AccentColor,
                PlanType = ingest.PlanType,
                Status = (nowUnix - fetchedAt) > 21600 ? "stale" : "ok",
                Source = ingest.Source,
                SourceLabel = ProviderIngestHelper.SourceLabelFor(ingest.Source),
                OfficialUsageUrl = OfficialUsageUrl,
                FetchedAtUnix = fetchedAt,
                PrimaryWindow = p,
                SecondaryWindow = s,
                ExtraWindows = extra,
                Activity = activity,
                CliPath = codexPath,
                LastError = rpcError
            };
        }

        if (ingestSnap is not null && (logSnap is null || ingestSnap.FetchedAtUnix >= logSnap.FetchedAtUnix))
        {
            return ingestSnap;
        }

        if (logSnap is not null)
        {
            return logSnap with { LastError = rpcError };
        }

        if (previous is not null && previous.PrimaryWindow is not null)
        {
            return PaceCalculator.RecalculateSnapshotPace(previous with
            {
                Status = "stale",
                Activity = activity,
                CliPath = codexPath,
                LastError = rpcError
            }, nowUnix);
        }

        return new ProviderSnapshot
        {
            ProviderId = ProviderId,
            DisplayName = DisplayName,
            AccentColor = AccentColor,
            Status = activity.TurnsLast7d > 0 ? "passive_only" : "setup_needed",
            Source = activity.TurnsLast7d > 0 ? "passive_activity" : "none",
            SourceLabel = activity.TurnsLast7d > 0 ? "Actividad local" : "Sin conectar",
            StatusMessage = string.IsNullOrEmpty(codexPath)
                ? "No se encontró el binario de Codex CLI ni eventos recientes con límites."
                : "Esperando respuesta de Codex app-server.",
            OfficialUsageUrl = OfficialUsageUrl,
            FetchedAtUnix = nowUnix,
            Activity = activity,
            SetupHint = "Instala @openai/codex globalmente o la extensión oficial de Codex en VS Code.",
            SetupCommand = "npm i -g @openai/codex",
            CliPath = codexPath,
            LastError = rpcError
        };
    }

    public static string? FindCodexBinary(string? customPath)
    {
        if (!string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
        {
            return customPath;
        }

        // 1. Check PATH
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var name in new[] { "codex.exe", "codex.cmd" })
            {
                var full = Path.Combine(dir.Trim(), name);
                if (File.Exists(full))
                {
                    return full;
                }
            }
        }

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        // 2. npm global
        var npmCodex = Path.Combine(appData, "npm", "codex.cmd");
        if (File.Exists(npmCodex))
        {
            return npmCodex;
        }

        // 3. VS Code / Cursor OpenAI Codex extension (newest version first)
        foreach (var extRoot in new[]
        {
            Path.Combine(userProfile, ".vscode", "extensions"),
            Path.Combine(userProfile, ".cursor", "extensions")
        })
        {
            if (!Directory.Exists(extRoot))
            {
                continue;
            }

            try
            {
                var candidates = Directory.GetDirectories(extRoot, "openai.chatgpt-*")
                    .OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase);

                foreach (var dir in candidates)
                {
                    var exe = Path.Combine(dir, "bin", "windows-x86_64", "codex.exe");
                    if (File.Exists(exe))
                    {
                        return exe;
                    }
                }
            }
            catch
            {
                // Ignore directory access errors.
            }
        }

        return null;
    }

    private async Task<(ProviderSnapshot? Snapshot, string? Error)> QueryAppServerAsync(
        string codexPath,
        long nowUnix,
        LocalActivity activity,
        CancellationToken ct)
    {
        Process? proc = null;
        try
        {
            var isCmd = codexPath.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ||
                        codexPath.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);

            var psi = new ProcessStartInfo
            {
                FileName = isCmd ? "cmd.exe" : codexPath,
                Arguments = isCmd ? $"/c \"\"{codexPath}\" app-server\"" : "app-server",
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            proc = Process.Start(psi);
            if (proc is null)
            {
                return (null, "No se pudo iniciar codex app-server.");
            }

            // Drain stderr so the child process can never block on a full pipe buffer.
            _ = proc.StandardError.ReadToEndAsync(CancellationToken.None);

            await proc.StandardInput.WriteLineAsync(
                "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"consume-station\",\"version\":\"1.0.0\"}}}");
            await proc.StandardInput.WriteLineAsync(
                "{\"jsonrpc\":\"2.0\",\"method\":\"initialized\",\"params\":{}}");
            await proc.StandardInput.WriteLineAsync(
                "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"account/rateLimits/read\",\"params\":{}}");
            await proc.StandardInput.FlushAsync(ct);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(8));

            while (!timeoutCts.IsCancellationRequested)
            {
                var line = await proc.StandardOutput.ReadLineAsync(timeoutCts.Token);
                if (line is null)
                {
                    break;
                }

                if (!line.Contains("\"id\":2", StringComparison.Ordinal) &&
                    !line.Contains("\"id\": 2", StringComparison.Ordinal))
                {
                    continue;
                }

                var parsed = ParseRpcRateLimitsResponse(line, nowUnix, activity, codexPath);
                if (parsed is not null)
                {
                    return (parsed, null);
                }

                return (null, "Respuesta RPC de Codex sin datos de límites (¿sesión iniciada?).");
            }

            return (null, "Tiempo agotado esperando respuesta de codex app-server.");
        }
        catch (OperationCanceledException)
        {
            return (null, "Consulta a Codex cancelada o tiempo agotado.");
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
        finally
        {
            if (proc is not null)
            {
                try
                {
                    if (!proc.HasExited)
                    {
                        proc.Kill(entireProcessTree: true);
                    }
                }
                catch { }
                proc.Dispose();
            }
        }
    }

    public static ProviderSnapshot? ParseRpcRateLimitsResponse(
        string jsonLine,
        long nowUnix,
        LocalActivity? activity = null,
        string? cliPath = null)
    {
        try
        {
            using var doc = JsonDocument.Parse(jsonLine);
            if (!doc.RootElement.TryGetProperty("result", out var result))
            {
                return null;
            }

            if (!result.TryGetProperty("rateLimits", out var rl) || rl.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var primary = ParseRpcWindow(rl, "primary", "primary", "Ventana 5h", 300, nowUnix);
            var secondary = ParseRpcWindow(rl, "secondary", "secondary", "Ventana 7d", 10080, nowUnix);

            var planType = rl.TryGetProperty("planType", out var pt) && pt.ValueKind == JsonValueKind.String
                ? pt.GetString()
                : null;

            int? resetCredits = null;
            if (result.TryGetProperty("rateLimitResetCredits", out var rrc) &&
                rrc.ValueKind == JsonValueKind.Object &&
                rrc.TryGetProperty("availableCount", out var ac) &&
                ac.ValueKind == JsonValueKind.Number)
            {
                resetCredits = ac.GetInt32();
            }

            var extra = new List<QuotaWindow>();
            if (result.TryGetProperty("rateLimitsByLimitId", out var byId) && byId.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in byId.EnumerateObject())
                {
                    if (prop.Name.Equals("codex", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    if (prop.Value.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    var limitName = prop.Value.TryGetProperty("limitName", out var ln) && ln.ValueKind == JsonValueKind.String
                        ? ln.GetString()
                        : prop.Name;

                    var extraPrimary = ParseRpcWindow(prop.Value, "primary", prop.Name, limitName ?? prop.Name, 300, nowUnix);
                    if (extraPrimary is not null)
                    {
                        extra.Add(extraPrimary);
                    }
                }
            }

            if (primary is null && secondary is null && extra.Count == 0)
            {
                return null;
            }

            return new ProviderSnapshot
            {
                ProviderId = ProviderIds.Codex,
                DisplayName = "Codex",
                AccentColor = "#10b981",
                PlanType = FormatPlanType(planType),
                Status = "ok",
                Source = "official_rpc",
                SourceLabel = "Codex RPC oficial",
                OfficialUsageUrl = "https://chatgpt.com/codex/settings/usage",
                FetchedAtUnix = nowUnix,
                PrimaryWindow = primary,
                SecondaryWindow = secondary,
                ExtraWindows = extra,
                ResetCreditsAvailable = resetCredits,
                Activity = activity,
                CliPath = cliPath
            };
        }
        catch
        {
            return null;
        }
    }

    private static QuotaWindow? ParseRpcWindow(
        JsonElement parent,
        string propName,
        string id,
        string defaultLabel,
        int defaultMins,
        long nowUnix)
    {
        if (!parent.TryGetProperty(propName, out var w) || w.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        double? used = TryReadDouble(w, "usedPercent") ?? TryReadDouble(w, "used_percent");
        int? mins = TryReadInt(w, "windowDurationMins") ?? TryReadInt(w, "window_minutes") ?? defaultMins;
        long? resetsAt = TryReadLong(w, "resetsAt") ?? TryReadLong(w, "resets_at");

        if (!used.HasValue)
        {
            return null;
        }

        var label = mins switch
        {
            300 => "Ventana 5h",
            10080 => "Ventana 7d",
            >= 1440 => $"Ventana {mins / 1440}d",
            >= 60 => $"Ventana {mins / 60}h",
            _ => defaultLabel
        };

        return PaceCalculator.BuildWindow(id, label, used, null, mins, resetsAt, nowUnix);
    }

    private ProviderSnapshot? ReadLatestSessionRateLimits(long nowUnix, LocalActivity activity, string? cliPath)
    {
        var sessionsDir = Path.Combine(_codexHome, "sessions");
        if (!Directory.Exists(sessionsDir))
        {
            return null;
        }

        try
        {
            var files = new DirectoryInfo(sessionsDir)
                .EnumerateFiles("*.jsonl", SearchOption.AllDirectories)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Take(15);

            foreach (var file in files)
            {
                ProviderSnapshot? latestInFile = null;
                foreach (var line in ReadLinesShared(file.FullName))
                {
                    if (!line.Contains("\"rate_limits\"", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var parsed = ParseSessionLogLine(line, nowUnix, activity, cliPath);
                    if (parsed is not null)
                    {
                        latestInFile = parsed;
                    }
                }

                if (latestInFile is not null)
                {
                    return latestInFile;
                }
            }
        }
        catch
        {
            // Ignore unreadable session files.
        }

        return null;
    }

    public static ProviderSnapshot? ParseSessionLogLine(
        string jsonLine,
        long nowUnix,
        LocalActivity? activity = null,
        string? cliPath = null)
    {
        try
        {
            using var doc = JsonDocument.Parse(jsonLine);
            if (!doc.RootElement.TryGetProperty("payload", out var payload) ||
                !payload.TryGetProperty("rate_limits", out var rl) ||
                rl.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var primary = ParseRpcWindow(rl, "primary", "primary", "Ventana 5h", 300, nowUnix);
            var secondary = ParseRpcWindow(rl, "secondary", "secondary", "Ventana 7d", 10080, nowUnix);
            if (primary is null && secondary is null)
            {
                return null;
            }

            long fetchedAt = nowUnix;
            if (doc.RootElement.TryGetProperty("timestamp", out var ts) &&
                ts.ValueKind == JsonValueKind.String &&
                DateTimeOffset.TryParse(ts.GetString(), out var dto))
            {
                fetchedAt = dto.ToUnixTimeSeconds();
            }

            var planType = rl.TryGetProperty("plan_type", out var pt) && pt.ValueKind == JsonValueKind.String
                ? pt.GetString()
                : null;

            return new ProviderSnapshot
            {
                ProviderId = ProviderIds.Codex,
                DisplayName = "Codex",
                AccentColor = "#10b981",
                PlanType = FormatPlanType(planType),
                Status = (nowUnix - fetchedAt) > 21600 ? "stale" : "ok",
                Source = "session_log",
                SourceLabel = "Logs de sesión",
                OfficialUsageUrl = "https://chatgpt.com/codex/settings/usage",
                FetchedAtUnix = fetchedAt,
                PrimaryWindow = primary,
                SecondaryWindow = secondary,
                Activity = activity,
                CliPath = cliPath
            };
        }
        catch
        {
            return null;
        }
    }

    private LocalActivity ScanLocalActivity(long nowUnix)
    {
        var sessionsDir = Path.Combine(_codexHome, "sessions");
        if (!Directory.Exists(sessionsDir))
        {
            return new LocalActivity();
        }

        long tokens5h = 0, tokens7d = 0;
        int turns5h = 0, turns7d = 0;
        long? lastActive = null;
        var cutoff7d = DateTime.UtcNow.AddDays(-7);
        var cutoff5hUnix = nowUnix - 18000;
        var cutoff7dUnix = nowUnix - 604800;

        try
        {
            var recentFiles = new DirectoryInfo(sessionsDir)
                .EnumerateFiles("*.jsonl", SearchOption.AllDirectories)
                .Where(f => f.LastWriteTimeUtc >= cutoff7d)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Take(40);

            foreach (var file in recentFiles)
            {
                foreach (var line in ReadLinesShared(file.FullName))
                {
                    if (!line.Contains("\"token_count\"", StringComparison.Ordinal))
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

                        if (!doc.RootElement.TryGetProperty("payload", out var payload) ||
                            !payload.TryGetProperty("info", out var info) ||
                            info.ValueKind != JsonValueKind.Object ||
                            !info.TryGetProperty("last_token_usage", out var lastUsage) ||
                            lastUsage.ValueKind != JsonValueKind.Object)
                        {
                            continue;
                        }

                        var input = TryReadLong(lastUsage, "input_tokens") ?? 0;
                        var cached = TryReadLong(lastUsage, "cached_input_tokens") ?? 0;
                        var output = TryReadLong(lastUsage, "output_tokens") ?? 0;
                        var uncachedTokens = Math.Max(0, input - cached) + output;

                        tokens7d += uncachedTokens;
                        turns7d++;
                        if (unix >= cutoff5hUnix)
                        {
                            tokens5h += uncachedTokens;
                            turns5h++;
                        }

                        if (!lastActive.HasValue || unix > lastActive.Value)
                        {
                            lastActive = unix;
                        }
                    }
                    catch
                    {
                        // Ignore malformed log line.
                    }
                }
            }
        }
        catch
        {
            // Ignore directory errors.
        }

        return new LocalActivity
        {
            TokensLast5h = tokens5h,
            TokensLast7d = tokens7d,
            TurnsLast5h = turns5h,
            TurnsLast7d = turns7d,
            LastActiveUnix = lastActive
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

    private static string? FormatPlanType(string? plan) =>
        string.IsNullOrWhiteSpace(plan)
            ? null
            : char.ToUpperInvariant(plan[0]) + plan[1..];

    private static double? TryReadDouble(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number ? p.GetDouble() : null;

    private static int? TryReadInt(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : null;

    private static long? TryReadLong(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt64() : null;
}
