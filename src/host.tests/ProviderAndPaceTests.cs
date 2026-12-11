using System.Text.Json.Nodes;
using ConsumeStation.Models;
using ConsumeStation.Providers;
using ConsumeStation.Services;
using Xunit;

namespace ConsumeStation.Tests;

public sealed class ProviderAndPaceTests
{
    [Fact]
    public void PaceCalculator_ComputesRemainingAndStatusesAccurately()
    {
        const long now = 1_800_000_000;

        // Surplus: 70% remaining with only 25% of 5h cycle left (45m remaining)
        var surplus = PaceCalculator.BuildWindow("p", "Ventana 5h", usedPercent: 30, remainingPercent: null, 300, now + 2700, now);
        Assert.Equal(70.0, surplus.RemainingPercent);
        Assert.Equal("surplus", surplus.Pace.Status);

        // Fast burn: 35% remaining with 80% of 5h cycle left (4h remaining)
        var fast = PaceCalculator.BuildWindow("p", "Ventana 5h", usedPercent: 65, remainingPercent: null, 300, now + 14400, now);
        Assert.Equal(35.0, fast.RemainingPercent);
        Assert.Equal("fast", fast.Pace.Status);

        // Critical: 12% remaining
        var critical = PaceCalculator.BuildWindow("p", "Ventana 5h", usedPercent: 88, remainingPercent: null, 300, now + 7200, now);
        Assert.Equal("critical", critical.Pace.Status);

        // Expired reset: now > resetsAt
        var renewed = PaceCalculator.BuildWindow("p", "Ventana 5h", usedPercent: 90, remainingPercent: null, 300, now - 60, now);
        Assert.Equal("renewed", renewed.Pace.Status);
    }

    [Fact]
    public void CodexProvider_ParsesOfficialAppServerRpcResponse()
    {
        const long now = 1_796_222_200;
        const string rpcJson = """
        {"id":2,"result":{"ordinaryUsageAllowed":true,"rateLimits":{"limitId":"codex","limitName":null,"primary":{"usedPercent":4,"windowDurationMins":300,"resetsAt":1796230595},"secondary":{"usedPercent":1,"windowDurationMins":10080,"resetsAt":1796817395},"planType":"plus"},"rateLimitsByLimitId":{"codex":{"limitId":"codex","primary":{"usedPercent":4,"windowDurationMins":300,"resetsAt":1796230595}}},"rateLimitResetCredits":{"availableCount":2}}}
        """;

        var snap = CodexProvider.ParseRpcRateLimitsResponse(rpcJson, now);
        Assert.NotNull(snap);
        Assert.Equal(ProviderIds.Codex, snap!.ProviderId);
        Assert.Equal("Plus", snap.PlanType);
        Assert.Equal(2, snap.ResetCreditsAvailable);
        Assert.Equal(96.0, snap.PrimaryWindow!.RemainingPercent);
        Assert.Equal(99.0, snap.SecondaryWindow!.RemainingPercent);
        Assert.Equal(1796230595, snap.PrimaryWindow.ResetsAtUnix);
    }

    [Fact]
    public void CodexProvider_ParsesSessionLogLineAndSkipsNullWindows()
    {
        const long now = 1_794_525_000;
        const string validLine = """
        {"timestamp":"2026-11-12T21:51:06.481Z","type":"event_msg","payload":{"type":"token_count","rate_limits":{"limit_id":"codex","primary":{"used_percent":5.0,"window_minutes":300,"resets_at":1794531393},"secondary":{"used_percent":3.0,"window_minutes":10080,"resets_at":1795031767},"plan_type":"plus"}}}
        """;
        const string nullLine = """
        {"timestamp":"2026-11-29T22:55:19.694Z","type":"event_msg","payload":{"type":"token_count","rate_limits":{"limit_id":"codex","primary":null,"secondary":null,"plan_type":null}}}
        """;

        var parsed = CodexProvider.ParseSessionLogLine(validLine, now);
        Assert.NotNull(parsed);
        Assert.Equal(95.0, parsed!.PrimaryWindow!.RemainingPercent);
        Assert.Equal(97.0, parsed.SecondaryWindow!.RemainingPercent);

        Assert.Null(CodexProvider.ParseSessionLogLine(nullLine, now));
    }

    [Fact]
    public void AntigravityProvider_ParsesJsonAndTextCliOutputs()
    {
        const long now = 1_800_000_000;

        const string jsonOutput = """
        {"quotas":[{"label":"Gemini Pro (5h)","remainingPercent":74,"windowDurationMins":300,"resetsAt":1800010800},{"label":"Weekly Pool","usedPercent":22,"windowDurationMins":10080,"resetsAt":1800500000}]}
        """;
        var jsonSnap = AntigravityProvider.ParseCliUsageOutput(jsonOutput, now);
        Assert.NotNull(jsonSnap);
        Assert.Equal(74.0, jsonSnap!.PrimaryWindow!.RemainingPercent);
        Assert.Equal(78.0, jsonSnap.SecondaryWindow!.RemainingPercent);

        const string textOutput = """
        Gemini 3 Pro: 82% remaining (resets in 3h 15m)
        Weekly quota: 15% used (resets in 4d 2h)
        """;
        var textSnap = AntigravityProvider.ParseCliUsageOutput(textOutput, now);
        Assert.NotNull(textSnap);
        Assert.Equal(82.0, textSnap!.PrimaryWindow!.RemainingPercent);
        Assert.Equal(now + (3 * 3600) + (15 * 60), textSnap.PrimaryWindow.ResetsAtUnix);
        Assert.Equal(85.0, textSnap.SecondaryWindow!.RemainingPercent);

        const string nestedFractionJson = """
        {"tier":"Google AI Pro","models":[{"model_id":"gemini-3-pro","remaining_fraction":0.64,"reset_time":"2027-01-15T12:00:00Z"}]}
        """;
        var fracSnap = AntigravityProvider.ParseCliUsageOutput(nestedFractionJson, now);
        Assert.NotNull(fracSnap);
        Assert.Equal("Google AI Pro", fracSnap!.PlanType);
        Assert.Equal(64.0, fracSnap.PrimaryWindow!.RemainingPercent);
        Assert.Equal("gemini-3-pro", fracSnap.PrimaryWindow.Label);
    }

    [Fact]
    public void ClaudeHookManager_InstallsAndRestoresExistingSettingsCleanly()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"consume-station-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        try
        {
            var store = new StateStore(Path.Combine(tempRoot, "state"));
            var claudeSettingsPath = Path.Combine(tempRoot, "settings.json");
            File.WriteAllText(claudeSettingsPath, """
            {
              "effortLevel": "high",
              "enabledPlugins": {
                "superpowers": true
              }
            }
            """);

            var manager = new ClaudeHookManager(store, claudeSettingsPath);
            Assert.False(manager.IsInstalled());

            var (installOk, _) = manager.Install();
            Assert.True(installOk);
            Assert.True(manager.IsInstalled());
            Assert.True(File.Exists(manager.HookScriptPath));

            var installedJson = JsonNode.Parse(File.ReadAllText(claudeSettingsPath)) as JsonObject;
            Assert.Equal("high", installedJson?["effortLevel"]?.GetValue<string>());
            Assert.Contains("claude-statusline.mjs", installedJson?["statusLine"]?["command"]?.GetValue<string>());

            var (uninstallOk, _) = manager.Uninstall();
            Assert.True(uninstallOk);
            Assert.False(manager.IsInstalled());

            var restoredJson = JsonNode.Parse(File.ReadAllText(claudeSettingsPath)) as JsonObject;
            Assert.Equal("high", restoredJson?["effortLevel"]?.GetValue<string>());
            Assert.Null(restoredJson?["statusLine"]);
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void RecommendBestProvider_PrefersHighestUsableQuota()
    {
        const long now = 1_800_000_000;
        var providers = new List<ProviderSnapshot>
        {
            new()
            {
                ProviderId = ProviderIds.Codex,
                DisplayName = "Codex",
                FetchedAtUnix = now,
                PrimaryWindow = PaceCalculator.BuildWindow("p", "5h", 80, null, 300, now + 7200, now)
            },
            new()
            {
                ProviderId = ProviderIds.Claude,
                DisplayName = "Claude Code",
                FetchedAtUnix = now,
                PrimaryWindow = PaceCalculator.BuildWindow("p", "5h", 12, null, 300, now + 10800, now)
            }
        };

        var (bestId, reason) = PaceCalculator.RecommendBestProvider(providers, now);
        Assert.Equal(ProviderIds.Claude, bestId);
        Assert.Contains("Claude Code", reason);
    }
}
