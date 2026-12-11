using System.Text.Json;
using System.Text.Json.Serialization;

namespace ConsumeStation.Models;

public static class ProviderIds
{
    public const string Codex = "codex";
    public const string Claude = "claude";
    public const string Antigravity = "antigravity";
}

public static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}

public sealed record PaceInfo
{
    public string Status { get; init; } = "unknown"; // surplus | on_track | fast | critical | renewed | unknown
    public string Label { get; init; } = "Sin ciclo activo";
    public double? CycleRemainingPercent { get; init; }
    public double? DeltaPercent { get; init; }
}

public sealed record QuotaWindow
{
    public string Id { get; init; } = "primary";
    public string Label { get; init; } = "Ventana 5h";
    public double UsedPercent { get; init; }
    public double RemainingPercent { get; init; }
    public int? WindowDurationMins { get; init; }
    public long? ResetsAtUnix { get; init; }
    public PaceInfo Pace { get; init; } = new();
}

public sealed record LocalActivity
{
    public long TokensLast5h { get; init; }
    public long TokensLast7d { get; init; }
    public int TurnsLast5h { get; init; }
    public int TurnsLast7d { get; init; }
    public long? LastActiveUnix { get; init; }
    public List<string> RecentModels { get; init; } = [];
}

public sealed record ProviderSnapshot
{
    public string ProviderId { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string AccentColor { get; init; } = "#38bdf8";
    public string? PlanType { get; init; }
    public string Status { get; init; } = "setup_needed"; // ok | stale | passive_only | setup_needed | error
    public string Source { get; init; } = "none"; // official_rpc | official_cli | passive_hook | session_log | browser_bridge | manual | passive_activity | none
    public string SourceLabel { get; init; } = "Sin conectar";
    public string? StatusMessage { get; init; }
    public string OfficialUsageUrl { get; init; } = "";
    public long FetchedAtUnix { get; init; }
    public QuotaWindow? PrimaryWindow { get; init; }
    public QuotaWindow? SecondaryWindow { get; init; }
    public List<QuotaWindow> ExtraWindows { get; init; } = [];
    public int? ResetCreditsAvailable { get; init; }
    public LocalActivity? Activity { get; init; }
    public string? SetupHint { get; init; }
    public string? SetupCommand { get; init; }
    public string? CliPath { get; init; }
    public string? LastError { get; init; }
}

public sealed class AppSettings
{
    public bool AutoStart { get; set; }
    public bool ShowMiniPill { get; set; }
    public bool EnableNotifications { get; set; } = true;
    public int LowQuotaThresholdPercent { get; set; } = 15;
    public int RecoveryNotifyBelowPercent { get; set; } = 30;
    public int IngestPort { get; set; } = 47832;
    public string IngestToken { get; set; } = "";
    public string Hotkey { get; set; } = "Alt+Q";
    public string? CustomCodexPath { get; set; }
    public string? CustomAgyPath { get; set; }
    public int MiniPillX { get; set; } = -1;
    public int MiniPillY { get; set; } = -1;
}

public sealed record PersistedState
{
    public Dictionary<string, ProviderSnapshot> Snapshots { get; init; } = new();
    public long SavedAtUnix { get; init; }
}

public sealed record AppStatePayload
{
    public List<ProviderSnapshot> Providers { get; init; } = [];
    public AppSettings Settings { get; init; } = new();
    public string? RecommendedProviderId { get; init; }
    public string? RecommendationReason { get; init; }
    public bool ClaudeHookInstalled { get; init; }
    public string BrowserExtensionPath { get; init; } = "";
    public long UpdatedAtUnix { get; init; }
    public bool IsRefreshing { get; init; }
}

public sealed record IngestWindowInput
{
    public string? Id { get; init; }
    public string? Label { get; init; }
    public double? UsedPercent { get; init; }
    public double? RemainingPercent { get; init; }
    public int? WindowDurationMins { get; init; }
    public long? ResetsAtUnix { get; init; }
}

public sealed record IngestPayload
{
    public string Provider { get; init; } = "";
    public string Source { get; init; } = "browser_bridge";
    public string? PlanType { get; init; }
    public long? FetchedAtUnix { get; init; }
    public IngestWindowInput? Primary { get; init; }
    public IngestWindowInput? Secondary { get; init; }
    public List<IngestWindowInput>? ExtraWindows { get; init; }
    public string? Note { get; init; }
}
