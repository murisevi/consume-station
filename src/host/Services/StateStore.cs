using System.Security.Cryptography;
using System.Text.Json;
using ConsumeStation.Models;

namespace ConsumeStation.Services;

public sealed class StateStore
{
    public string BaseDir { get; }
    public string ConfigPath => Path.Combine(BaseDir, "config.json");
    public string StatePath => Path.Combine(BaseDir, "state.json");
    public string IngestDir => Path.Combine(BaseDir, "ingest");
    public string HooksDir => Path.Combine(BaseDir, "hooks");

    private readonly object _lock = new();

    public StateStore(string? baseDir = null)
    {
        BaseDir = baseDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".consume-station");

        Directory.CreateDirectory(BaseDir);
        Directory.CreateDirectory(IngestDir);
        Directory.CreateDirectory(HooksDir);
    }

    public AppSettings LoadSettings()
    {
        lock (_lock)
        {
            AppSettings settings;
            if (File.Exists(ConfigPath))
            {
                try
                {
                    var json = File.ReadAllText(ConfigPath);
                    settings = JsonSerializer.Deserialize<AppSettings>(json, JsonDefaults.Options) ?? new AppSettings();
                }
                catch
                {
                    settings = new AppSettings();
                }
            }
            else
            {
                settings = new AppSettings();
            }

            var dirty = false;
            if (string.IsNullOrWhiteSpace(settings.IngestToken))
            {
                settings.IngestToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
                dirty = true;
            }
            if (settings.IngestPort <= 1024 || settings.IngestPort > 65535)
            {
                settings.IngestPort = 47832;
                dirty = true;
            }
            if (settings.LowQuotaThresholdPercent is < 1 or > 80)
            {
                settings.LowQuotaThresholdPercent = 15;
                dirty = true;
            }

            if (dirty || !File.Exists(ConfigPath))
            {
                SaveSettingsLocked(settings);
            }

            return settings;
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        lock (_lock)
        {
            SaveSettingsLocked(settings);
        }
    }

    public PersistedState LoadState()
    {
        lock (_lock)
        {
            if (!File.Exists(StatePath))
            {
                return new PersistedState();
            }

            try
            {
                var json = File.ReadAllText(StatePath);
                return JsonSerializer.Deserialize<PersistedState>(json, JsonDefaults.Options) ?? new PersistedState();
            }
            catch
            {
                return new PersistedState();
            }
        }
    }

    public void SaveState(PersistedState state)
    {
        lock (_lock)
        {
            WriteAtomic(StatePath, JsonSerializer.Serialize(state, JsonDefaults.Options));
        }
    }

    public IngestPayload? ReadIngestFile(string providerId)
    {
        var path = Path.Combine(IngestDir, $"{providerId}.json");
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return JsonSerializer.Deserialize<IngestPayload>(fs, JsonDefaults.Options);
        }
        catch
        {
            return null;
        }
    }

    public void WriteIngestFile(IngestPayload payload)
    {
        var safeId = NormalizeProviderId(payload.Provider);
        if (safeId is null)
        {
            throw new ArgumentException($"Unsupported provider '{payload.Provider}'.");
        }

        var normalized = payload with
        {
            Provider = safeId,
            FetchedAtUnix = payload.FetchedAtUnix ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        };

        var path = Path.Combine(IngestDir, $"{safeId}.json");
        lock (_lock)
        {
            WriteAtomic(path, JsonSerializer.Serialize(normalized, JsonDefaults.Options));
        }
    }

    public static string? NormalizeProviderId(string? raw)
    {
        return raw?.Trim().ToLowerInvariant() switch
        {
            "codex" or "openai" or "chatgpt" => ProviderIds.Codex,
            "claude" or "anthropic" or "claude-code" => ProviderIds.Claude,
            "antigravity" or "gemini" or "agy" or "google" => ProviderIds.Antigravity,
            _ => null
        };
    }

    private void SaveSettingsLocked(AppSettings settings)
    {
        WriteAtomic(ConfigPath, JsonSerializer.Serialize(settings, JsonDefaults.Options));
    }

    public static void WriteAtomic(string destinationPath, string content)
    {
        var dir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmpPath = $"{destinationPath}.{Guid.NewGuid():N}.tmp";
        File.WriteAllText(tmpPath, content);
        File.Move(tmpPath, destinationPath, overwrite: true);
    }
}
