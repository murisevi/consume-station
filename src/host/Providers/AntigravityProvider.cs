using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ConsumeStation.Models;
using ConsumeStation.Services;

namespace ConsumeStation.Providers;

public sealed partial class AntigravityProvider : IQuotaProvider
{
    private readonly StateStore _store;
    private readonly string _geminiHome;
    private readonly string _t3ProvidersDir;
    private DateTimeOffset _lastCliAttempt = DateTimeOffset.MinValue;
    private int _consecutiveCliFailures;

    private static readonly TimeSpan AutoCliTtl = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ManualCliCooldown = TimeSpan.FromSeconds(15);

    public string ProviderId => ProviderIds.Antigravity;
    public string DisplayName => "Gemini / Antigravity";
    public string AccentColor => "#38bdf8"; // Sky blue
    public string OfficialUsageUrl => "https://antigravity.google/docs/cli/reference";

    public const string OfficialInstallCommand =
        "Set-ExecutionPolicy RemoteSigned -Scope CurrentUser; iwr -useb https://antigravity.google/cli/install.ps1 | iex";

    public AntigravityProvider(StateStore store, string? geminiHome = null, string? t3ProvidersDir = null)
    {
        _store = store;
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        _geminiHome = geminiHome ?? Path.Combine(userProfile, ".gemini", "antigravity");
        _t3ProvidersDir = t3ProvidersDir ?? Path.Combine(userProfile, ".t3", "userdata", "providers", "antigravity");
    }

    public async Task<ProviderSnapshot> FetchAsync(
        AppSettings settings,
        ProviderSnapshot? previous,
        bool force,
        CancellationToken ct)
    {
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var agyPath = FindAgyBinary(settings.CustomAgyPath);
        var activity = ScanLocalActivity(nowUnix);

        var cooldown = force ? ManualCliCooldown : AutoCliTtl;
        if (_consecutiveCliFailures >= 3 && !force)
        {
            cooldown = TimeSpan.FromMinutes(20);
        }

        string? cliError = null;
        var needsCliLogin = false;
        var shouldRunCli = !string.IsNullOrEmpty(agyPath) &&
                           (DateTimeOffset.UtcNow - _lastCliAttempt >= cooldown || previous?.PrimaryWindow is null);

        if (shouldRunCli)
        {
            _lastCliAttempt = DateTimeOffset.UtcNow;
            var (cliSnap, err, loginRequired) = await QueryOfficialCliAsync(agyPath!, nowUnix, activity, ct);
            if (cliSnap is not null)
            {
                _consecutiveCliFailures = 0;
                return cliSnap;
            }

            _consecutiveCliFailures++;
            cliError = err;
            needsCliLogin = loginRequired;
        }
        else if (previous is not null && previous.Source == "official_cli" && previous.PrimaryWindow is not null)
        {
            return PaceCalculator.RecalculateSnapshotPace(previous with
            {
                Activity = activity,
                CliPath = agyPath
            }, nowUnix);
        }

        // Layer 2: Ingest file (browser bridge or manual quick-sync)
        var ingest = _store.ReadIngestFile(ProviderId);
        if (ingest is not null && (ingest.Primary is not null || ingest.Secondary is not null || ingest.ExtraWindows?.Count > 0))
        {
            var (primary, secondary, extra) = ProviderIngestHelper.ParseIngestWindows(ingest, nowUnix);
            var fetchedAt = ingest.FetchedAtUnix ?? nowUnix;
            return new ProviderSnapshot
            {
                ProviderId = ProviderId,
                DisplayName = DisplayName,
                AccentColor = AccentColor,
                PlanType = ingest.PlanType ?? "Google AI",
                Status = (nowUnix - fetchedAt) > 21600 ? "stale" : "ok",
                Source = ingest.Source,
                SourceLabel = ProviderIngestHelper.SourceLabelFor(ingest.Source),
                OfficialUsageUrl = OfficialUsageUrl,
                FetchedAtUnix = fetchedAt,
                PrimaryWindow = primary,
                SecondaryWindow = secondary,
                ExtraWindows = extra,
                Activity = activity,
                CliPath = agyPath,
                LastError = needsCliLogin ? null : cliError
            };
        }

        if (previous is not null && previous.PrimaryWindow is not null)
        {
            return PaceCalculator.RecalculateSnapshotPace(previous with
            {
                Status = "stale",
                Activity = activity,
                CliPath = agyPath,
                LastError = cliError
            }, nowUnix);
        }

        var hasActivity = activity.TurnsLast7d > 0;
        var missingCli = string.IsNullOrEmpty(agyPath);

        string statusMsg;
        if (missingCli)
        {
            statusMsg = "Instala el CLI oficial `agy` para leer tu cuota real automáticamente (0 tokens).";
        }
        else if (needsCliLogin)
        {
            statusMsg = "CLI oficial `agy` detectado. Inicia sesión una sola vez con Google para leer tu cuota en vivo (0 tokens).";
        }
        else
        {
            statusMsg = "CLI `agy` detectado pero aún sin lectura de cuota.";
        }

        return new ProviderSnapshot
        {
            ProviderId = ProviderId,
            DisplayName = DisplayName,
            AccentColor = AccentColor,
            Status = hasActivity ? "passive_only" : "setup_needed",
            Source = hasActivity ? "passive_activity" : "none",
            SourceLabel = needsCliLogin
                ? "CLI agy · falta login"
                : hasActivity ? "Actividad local (T3/App)" : "CLI agy no instalado",
            StatusMessage = statusMsg,
            OfficialUsageUrl = OfficialUsageUrl,
            FetchedAtUnix = nowUnix,
            Activity = activity,
            SetupHint = missingCli
                ? "Ejecuta el instalador oficial de `agy` en PowerShell e inicia sesión con `agy`."
                : "Pulsa 'Iniciar sesión en agy' para autenticar el CLI oficial con tu cuenta de Google.",
            SetupCommand = missingCli ? OfficialInstallCommand : null,
            CliPath = agyPath,
            LastError = needsCliLogin ? null : cliError
        };
    }

    public static string? FindAgyBinary(string? customPath)
    {
        if (!string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
        {
            return customPath;
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var name in new[] { "agy.exe", "agy.cmd", "agy.bat" })
            {
                var full = Path.Combine(dir.Trim(), name);
                if (File.Exists(full))
                {
                    return full;
                }
            }
        }

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        var candidates = new[]
        {
            // Official Windows installer default location (%LOCALAPPDATA%\agy\bin\agy.exe)
            Path.Combine(localAppData, "agy", "bin", "agy.exe"),
            Path.Combine(userProfile, ".local", "bin", "agy.exe"),
            Path.Combine(userProfile, ".antigravity", "bin", "agy.exe"),
            Path.Combine(userProfile, ".gemini", "antigravity", "bin", "agy.exe"),
            Path.Combine(localAppData, "Programs", "Antigravity", "bin", "agy.exe"),
            Path.Combine(localAppData, "Programs", "Antigravity", "agy.exe")
        };

        return candidates.FirstOrDefault(File.Exists);
    }

    private async Task<(ProviderSnapshot? Snapshot, string? Error, bool NeedsLogin)> QueryOfficialCliAsync(
        string agyPath,
        long nowUnix,
        LocalActivity activity,
        CancellationToken ct)
    {
        Process? proc = null;
        try
        {
            var isCmd = agyPath.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ||
                        agyPath.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);

            var psi = new ProcessStartInfo
            {
                FileName = isCmd ? "cmd.exe" : agyPath,
                Arguments = isCmd
                    ? $"/c \"\"{agyPath}\" usage --json\""
                    : "usage --json",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            proc = Process.Start(psi);
            if (proc is null)
            {
                return (null, "No se pudo ejecutar el CLI `agy`.", false);
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(12));

            var stdoutTask = proc.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var stderrTask = proc.StandardError.ReadToEndAsync(timeoutCts.Token);
            await proc.WaitForExitAsync(timeoutCts.Token);

            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            var combined = $"{stdout}\n{stderr}";

            if (combined.Contains("sign in", StringComparison.OrdinalIgnoreCase) ||
                combined.Contains("not authenticated", StringComparison.OrdinalIgnoreCase) ||
                combined.Contains("login", StringComparison.OrdinalIgnoreCase))
            {
                return (null, "Inicia sesión en el CLI `agy` para ver tu cuota.", true);
            }

            var parsed = ParseCliUsageOutput(stdout, nowUnix, activity, agyPath);
            if (parsed is not null)
            {
                return (parsed, null, false);
            }

            var errMsg = string.IsNullOrWhiteSpace(stderr)
                ? "El CLI `agy usage --json` no devolvió datos de cuota reconocibles."
                : stderr.Trim().Split('\n')[0];
            return (null, errMsg, false);
        }
        catch (OperationCanceledException)
        {
            return (null, "Tiempo agotado consultando `agy usage`.", false);
        }
        catch (Exception ex)
        {
            return (null, ex.Message, false);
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

    public static ProviderSnapshot? ParseCliUsageOutput(
        string rawOutput,
        long nowUnix,
        LocalActivity? activity = null,
        string? cliPath = null)
    {
        if (string.IsNullOrWhiteSpace(rawOutput))
        {
            return null;
        }

        // 1. Try structured JSON first (supports arrays, nested quota objects, remaining_fraction, etc.)
        var trimmed = rawOutput.Trim();
        var jsonStart = trimmed.IndexOfAny(['{', '[']);
        if (jsonStart >= 0)
        {
            try
            {
                using var doc = JsonDocument.Parse(trimmed[jsonStart..]);
                var root = doc.RootElement;

                var extracted = new List<QuotaWindow>();
                string? planType = null;

                if (root.ValueKind == JsonValueKind.Object)
                {
                    planType = TryReadString(root, "plan", "planType", "plan_type", "tier", "subscription_tier", "subscriptionTier");
                }

                CollectJsonQuotaWindows(root, null, extracted, nowUnix);
                if (extracted.Count > 0)
                {
                    return BuildSnapshotFromWindows(extracted, planType, nowUnix, activity, cliPath);
                }

                // If JSON wraps a plain text response field, fall through to text parser
                if (root.ValueKind == JsonValueKind.Object)
                {
                    var textBody = TryReadString(root, "response", "result", "text", "output");
                    if (!string.IsNullOrWhiteSpace(textBody))
                    {
                        trimmed = textBody;
                    }
                }
            }
            catch
            {
                // Fall through to text parser
            }
        }

        // 2. Defensive text parser for lines like:
        //    "Gemini Pro: 72% remaining (resets in 3h 12m)"
        //    "5-hour quota: 18% used · resets in 4h 05m"
        var parsedWindows = new List<QuotaWindow>();
        var lines = trimmed.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var line in lines)
        {
            var pctMatch = PercentRegex().Match(line);
            if (!pctMatch.Success)
            {
                continue;
            }

            if (!double.TryParse(pctMatch.Groups[1].Value, CultureInfo.InvariantCulture, out var pct))
            {
                continue;
            }

            var isUsed = line.Contains("used", StringComparison.OrdinalIgnoreCase) ||
                         line.Contains("usado", StringComparison.OrdinalIgnoreCase);

            var labelPart = line[..pctMatch.Index].Trim(':', '-', '•', ' ');
            if (string.IsNullOrWhiteSpace(labelPart))
            {
                labelPart = line.Contains("week", StringComparison.OrdinalIgnoreCase) || line.Contains("7d", StringComparison.OrdinalIgnoreCase)
                    ? "Ventana 7d"
                    : "Ventana 5h";
            }

            var isWeekly = labelPart.Contains("week", StringComparison.OrdinalIgnoreCase) ||
                           labelPart.Contains("7d", StringComparison.OrdinalIgnoreCase) ||
                           labelPart.Contains("seman", StringComparison.OrdinalIgnoreCase);

            long? resetsAt = ParseResetDurationFromText(line, nowUnix);

            parsedWindows.Add(PaceCalculator.BuildWindow(
                $"agy_{parsedWindows.Count}",
                labelPart,
                isUsed ? pct : null,
                isUsed ? null : pct,
                isWeekly ? 10080 : 300,
                resetsAt,
                nowUnix));
        }

        return parsedWindows.Count > 0
            ? BuildSnapshotFromWindows(parsedWindows, null, nowUnix, activity, cliPath)
            : null;
    }

    private static void CollectJsonQuotaWindows(
        JsonElement el,
        string? inheritedLabel,
        List<QuotaWindow> results,
        long nowUnix)
    {
        if (el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray())
            {
                CollectJsonQuotaWindows(item, inheritedLabel, results, nowUnix);
            }
            return;
        }

        if (el.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        // Check if this object itself represents a quota bucket/window
        var rem = TryReadDouble(el, "remainingPercent", "remaining_percent", "remainingPercentage", "remaining_percentage");
        var used = TryReadDouble(el, "usedPercent", "used_percent", "usedPercentage", "used_percentage");

        if (!rem.HasValue && TryReadDouble(el, "remainingFraction", "remaining_fraction") is double rf)
        {
            rem = rf <= 1.0 ? rf * 100.0 : rf;
        }

        if (!used.HasValue && TryReadDouble(el, "usedFraction", "used_fraction") is double uf)
        {
            used = uf <= 1.0 ? uf * 100.0 : uf;
        }

        if (rem.HasValue || used.HasValue)
        {
            var label = TryReadString(el, "label", "displayName", "display_name", "name", "model", "modelId", "model_id", "group", "pool")
                        ?? inheritedLabel
                        ?? $"Grupo {results.Count + 1}";

            var isWeekly = label.Contains("week", StringComparison.OrdinalIgnoreCase) ||
                           label.Contains("7d", StringComparison.OrdinalIgnoreCase) ||
                           label.Contains("seman", StringComparison.OrdinalIgnoreCase);

            var mins = TryReadInt(el, "windowDurationMins", "window_duration_mins", "windowMinutes", "window_minutes")
                       ?? (isWeekly ? 10080 : 300);

            var resetsAt = TryReadResetsAt(el);

            // Avoid duplicate buckets with identical label
            if (!results.Any(r => r.Label.Equals(label, StringComparison.OrdinalIgnoreCase)))
            {
                results.Add(PaceCalculator.BuildWindow(
                    $"agy_{results.Count}",
                    label,
                    used,
                    rem,
                    mins,
                    resetsAt,
                    nowUnix));
            }
            return;
        }

        // Recurse into known container properties or nested objects
        foreach (var prop in el.EnumerateObject())
        {
            if (prop.Value.ValueKind is JsonValueKind.Array or JsonValueKind.Object)
            {
                var nextLabel = IsContainerKey(prop.Name) ? inheritedLabel : prop.Name;
                CollectJsonQuotaWindows(prop.Value, nextLabel, results, nowUnix);
            }
        }
    }

    private static bool IsContainerKey(string key) =>
        key.Equals("quotas", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("models", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("buckets", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("groups", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("items", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("windows", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("data", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("usage", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("quota", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("modelQuotas", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("model_quotas", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("quotaInfo", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("quota_info", StringComparison.OrdinalIgnoreCase);

    private static ProviderSnapshot BuildSnapshotFromWindows(
        List<QuotaWindow> windows,
        string? planType,
        long nowUnix,
        LocalActivity? activity,
        string? cliPath)
    {
        return new ProviderSnapshot
        {
            ProviderId = ProviderIds.Antigravity,
            DisplayName = "Gemini / Antigravity",
            AccentColor = "#38bdf8",
            PlanType = string.IsNullOrWhiteSpace(planType) ? "Google AI" : planType,
            Status = "ok",
            Source = "official_cli",
            SourceLabel = "CLI agy oficial",
            OfficialUsageUrl = "https://antigravity.google/docs/cli/reference",
            FetchedAtUnix = nowUnix,
            PrimaryWindow = windows[0],
            SecondaryWindow = windows.Count > 1 ? windows[1] : null,
            ExtraWindows = windows.Count > 2 ? windows.Skip(2).ToList() : [],
            Activity = activity,
            CliPath = cliPath
        };
    }

    private LocalActivity ScanLocalActivity(long nowUnix)
    {
        int turns5h = 0, turns7d = 0;
        long? lastActive = null;
        var cutoff5h = DateTime.UtcNow.AddHours(-5);
        var cutoff7d = DateTime.UtcNow.AddDays(-7);

        var scanDirs = new List<string>();
        var convDir = Path.Combine(_geminiHome, "conversations");
        if (Directory.Exists(convDir))
        {
            scanDirs.Add(convDir);
        }

        if (Directory.Exists(_t3ProvidersDir))
        {
            try
            {
                foreach (var hashDir in Directory.GetDirectories(_t3ProvidersDir))
                {
                    var brainDir = Path.Combine(hashDir, "antigravity-acp", "brain");
                    if (Directory.Exists(brainDir))
                    {
                        scanDirs.Add(brainDir);
                    }
                }
            }
            catch { }
        }

        foreach (var dir in scanDirs)
        {
            try
            {
                var entries = new DirectoryInfo(dir).EnumerateFileSystemInfos();
                foreach (var entry in entries)
                {
                    var mtime = entry.LastWriteTimeUtc;
                    if (mtime < cutoff7d)
                    {
                        continue;
                    }

                    turns7d++;
                    if (mtime >= cutoff5h)
                    {
                        turns5h++;
                    }

                    var unix = new DateTimeOffset(mtime, TimeSpan.Zero).ToUnixTimeSeconds();
                    if (!lastActive.HasValue || unix > lastActive.Value)
                    {
                        lastActive = unix;
                    }
                }
            }
            catch { }
        }

        return new LocalActivity
        {
            TurnsLast5h = turns5h,
            TurnsLast7d = turns7d,
            LastActiveUnix = lastActive
        };
    }

    private static long? ParseResetDurationFromText(string text, long nowUnix)
    {
        var iso = IsoTimestampRegex().Match(text);
        if (iso.Success && DateTimeOffset.TryParse(iso.Value, out var dto))
        {
            return dto.ToUnixTimeSeconds();
        }

        foreach (Match rel in RelativeResetRegex().Matches(text))
        {
            long seconds = 0;
            if (rel.Groups["d"].Success && int.TryParse(rel.Groups["d"].Value, out var d)) seconds += d * 86400L;
            if (rel.Groups["h"].Success && int.TryParse(rel.Groups["h"].Value, out var h)) seconds += h * 3600L;
            if (rel.Groups["m"].Success && int.TryParse(rel.Groups["m"].Value, out var m)) seconds += m * 60L;
            if (seconds > 0)
            {
                return nowUnix + seconds;
            }
        }

        return null;
    }

    private static long? TryReadResetsAt(JsonElement item)
    {
        foreach (var name in new[] { "resetsAt", "resets_at", "resetTime", "reset_time", "resetsAtUnix", "reset_at" })
        {
            if (!item.TryGetProperty(name, out var prop)) continue;
            if (prop.ValueKind == JsonValueKind.Number)
            {
                var val = prop.GetInt64();
                return val > 10_000_000_000L ? val / 1000L : val;
            }
            if (prop.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(prop.GetString(), out var dto))
            {
                return dto.ToUnixTimeSeconds();
            }
        }
        return null;
    }

    private static string? TryReadString(JsonElement el, params string[] names)
    {
        foreach (var name in names)
        {
            if (el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String)
            {
                var s = p.GetString();
                if (!string.IsNullOrWhiteSpace(s)) return s;
            }
        }
        return null;
    }

    private static double? TryReadDouble(JsonElement el, params string[] names)
    {
        foreach (var name in names)
        {
            if (el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number)
            {
                return p.GetDouble();
            }
        }
        return null;
    }

    private static int? TryReadInt(JsonElement el, params string[] names)
    {
        foreach (var name in names)
        {
            if (el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number)
            {
                return p.GetInt32();
            }
        }
        return null;
    }

    [GeneratedRegex(@"(\d+(?:\.\d+)?)\s*%")]
    private static partial Regex PercentRegex();

    [GeneratedRegex(@"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:Z|[+-]\d{2}:\d{2})")]
    private static partial Regex IsoTimestampRegex();

    [GeneratedRegex(@"\b(?:(?<d>\d+)\s*d(?:ays?|ías?)?\s*(?:(?<h>\d+)\s*h(?:r|ours?|oras?)?\s*)?(?:(?<m>\d+)\s*m(?:in|ins?|inutes?|inutos?)?)?|(?<h>\d+)\s*h(?:r|ours?|oras?)?\s*(?:(?<m>\d+)\s*m(?:in|ins?|inutes?|inutos?)?)?|(?<m>\d+)\s*m(?:in|ins?|inutes?|inutos?)?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex RelativeResetRegex();
}
