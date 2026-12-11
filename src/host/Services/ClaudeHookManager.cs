using System.Text.Json;
using System.Text.Json.Nodes;

namespace ConsumeStation.Services;

public sealed class ClaudeHookManager
{
    private readonly StateStore _store;
    private readonly string _claudeSettingsPath;

    public string HookScriptPath => Path.Combine(_store.HooksDir, "claude-statusline.mjs");
    private string BackupPath => Path.Combine(_store.HooksDir, "previous-claude-statusline.json");

    public ClaudeHookManager(StateStore store, string? claudeSettingsPath = null)
    {
        _store = store;
        _claudeSettingsPath = claudeSettingsPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".claude",
            "settings.json");
    }

    public bool IsInstalled()
    {
        if (!File.Exists(_claudeSettingsPath) || !File.Exists(HookScriptPath))
        {
            return false;
        }

        try
        {
            var root = JsonNode.Parse(File.ReadAllText(_claudeSettingsPath)) as JsonObject;
            var cmd = root?["statusLine"]?["command"]?.GetValue<string>();
            return !string.IsNullOrWhiteSpace(cmd) &&
                   cmd.Contains("claude-statusline.mjs", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public (bool Ok, string Message) Install()
    {
        try
        {
            Directory.CreateDirectory(_store.HooksDir);
            Directory.CreateDirectory(_store.IngestDir);

            var claudeDir = Path.GetDirectoryName(_claudeSettingsPath);
            if (!string.IsNullOrEmpty(claudeDir))
            {
                Directory.CreateDirectory(claudeDir);
            }

            WriteHookScript();

            JsonObject root;
            if (File.Exists(_claudeSettingsPath))
            {
                root = JsonNode.Parse(File.ReadAllText(_claudeSettingsPath)) as JsonObject ?? new JsonObject();
            }
            else
            {
                root = new JsonObject();
            }

            if (root["statusLine"] is JsonNode existingNode)
            {
                var existingCmd = existingNode["command"]?.GetValue<string>() ?? "";
                if (!existingCmd.Contains("claude-statusline.mjs", StringComparison.OrdinalIgnoreCase))
                {
                    StateStore.WriteAtomic(BackupPath, existingNode.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                }
            }

            var normalizedScript = HookScriptPath.Replace('\\', '/');
            root["statusLine"] = new JsonObject
            {
                ["type"] = "command",
                ["command"] = $"node \"{normalizedScript}\""
            };

            StateStore.WriteAtomic(
                _claudeSettingsPath,
                root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

            return (true, "Hook statusLine de Claude Code activado. En tu próxima sesión de Claude CLI se sincronizará automáticamente.");
        }
        catch (Exception ex)
        {
            return (false, $"No se pudo activar el hook: {ex.Message}");
        }
    }

    public (bool Ok, string Message) Uninstall()
    {
        try
        {
            if (!File.Exists(_claudeSettingsPath))
            {
                return (true, "No existía configuración de Claude Code.");
            }

            var root = JsonNode.Parse(File.ReadAllText(_claudeSettingsPath)) as JsonObject ?? new JsonObject();

            if (File.Exists(BackupPath))
            {
                var previous = JsonNode.Parse(File.ReadAllText(BackupPath));
                if (previous is not null)
                {
                    root["statusLine"] = previous;
                }
                else
                {
                    root.Remove("statusLine");
                }
                File.Delete(BackupPath);
            }
            else
            {
                root.Remove("statusLine");
            }

            StateStore.WriteAtomic(
                _claudeSettingsPath,
                root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

            return (true, "Hook statusLine de Claude Code desactivado y configuración restaurada.");
        }
        catch (Exception ex)
        {
            return (false, $"No se pudo desactivar el hook: {ex.Message}");
        }
    }

    private void WriteHookScript()
    {
        var ingestPath = Path.Combine(_store.IngestDir, "claude.json").Replace('\\', '/');
        var backupPath = BackupPath.Replace('\\', '/');

        var script = $$"""
            #!/usr/bin/env node
            import fs from 'node:fs';
            import path from 'node:path';
            import { spawnSync } from 'node:child_process';

            const INGEST_PATH = {{JsonSerializer.Serialize(ingestPath)}};
            const BACKUP_PATH = {{JsonSerializer.Serialize(backupPath)}};

            let raw = '';
            process.stdin.setEncoding('utf8');
            for await (const chunk of process.stdin) {
              raw += chunk;
            }

            let data = null;
            try {
              data = raw.trim() ? JSON.parse(raw) : null;
            } catch {
              data = null;
            }

            if (data && data.rate_limits) {
              const rl = data.rate_limits;
              const five = rl.five_hour;
              const seven = rl.seven_day;

              if (five || seven) {
                const payload = {
                  provider: 'claude',
                  source: 'passive_hook',
                  planType: data.plan_type ?? null,
                  fetchedAtUnix: Math.floor(Date.now() / 1000),
                  primary: five ? {
                    id: 'five_hour',
                    label: 'Ventana 5h',
                    usedPercent: Number(five.used_percentage ?? 0),
                    windowDurationMins: 300,
                    resetsAtUnix: five.resets_at ? Number(five.resets_at) : null
                  } : null,
                  secondary: seven ? {
                    id: 'seven_day',
                    label: 'Ventana 7d',
                    usedPercent: Number(seven.used_percentage ?? 0),
                    windowDurationMins: 10080,
                    resetsAtUnix: seven.resets_at ? Number(seven.resets_at) : null
                  } : null
                };

                try {
                  fs.mkdirSync(path.dirname(INGEST_PATH), { recursive: true });
                  const tmp = `${INGEST_PATH}.${process.pid}.tmp`;
                  fs.writeFileSync(tmp, JSON.stringify(payload, null, 2), 'utf8');
                  fs.renameSync(tmp, INGEST_PATH);
                } catch {
                  // Never break Claude Code's status line rendering.
                }
              }
            }

            // Chain previously configured statusLine if present.
            try {
              if (fs.existsSync(BACKUP_PATH)) {
                const prev = JSON.parse(fs.readFileSync(BACKUP_PATH, 'utf8'));
                if (prev && prev.command) {
                  const res = spawnSync(prev.command, { input: raw, shell: true, encoding: 'utf8', timeout: 2500 });
                  if (res.stdout) {
                    process.stdout.write(res.stdout);
                    process.exit(0);
                  }
                }
              }
            } catch {
              // Fall back to default concise status line.
            }

            const model = data?.model?.display_name ?? 'Claude';
            const rem5 = data?.rate_limits?.five_hour?.used_percentage != null
              ? `${Math.max(0, Math.round(100 - Number(data.rate_limits.five_hour.used_percentage)))}%`
              : null;
            const rem7 = data?.rate_limits?.seven_day?.used_percentage != null
              ? `${Math.max(0, Math.round(100 - Number(data.rate_limits.seven_day.used_percentage)))}%`
              : null;

            const parts = [model];
            if (rem5) parts.push(`5h ${rem5}`);
            if (rem7) parts.push(`7d ${rem7}`);
            process.stdout.write(parts.join(' · '));
            """;

        StateStore.WriteAtomic(HookScriptPath, script);
    }
}
