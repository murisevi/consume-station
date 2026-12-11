using ConsumeStation.Models;
using ConsumeStation.Services;

namespace ConsumeStation.Providers;

public interface IQuotaProvider
{
    string ProviderId { get; }
    string DisplayName { get; }
    string AccentColor { get; }
    string OfficialUsageUrl { get; }

    Task<ProviderSnapshot> FetchAsync(
        AppSettings settings,
        ProviderSnapshot? previous,
        bool force,
        CancellationToken ct);
}

public static class ProviderIngestHelper
{
    public static (QuotaWindow? Primary, QuotaWindow? Secondary, List<QuotaWindow> Extra) ParseIngestWindows(
        IngestPayload ingest,
        long nowUnix)
    {
        QuotaWindow? primary = ingest.Primary is null
            ? null
            : PaceCalculator.BuildWindow(
                ingest.Primary.Id ?? "primary",
                ingest.Primary.Label ?? "Ventana 5h",
                ingest.Primary.UsedPercent,
                ingest.Primary.RemainingPercent,
                ingest.Primary.WindowDurationMins ?? 300,
                ingest.Primary.ResetsAtUnix,
                nowUnix);

        QuotaWindow? secondary = ingest.Secondary is null
            ? null
            : PaceCalculator.BuildWindow(
                ingest.Secondary.Id ?? "secondary",
                ingest.Secondary.Label ?? "Ventana 7d",
                ingest.Secondary.UsedPercent,
                ingest.Secondary.RemainingPercent,
                ingest.Secondary.WindowDurationMins ?? 10080,
                ingest.Secondary.ResetsAtUnix,
                nowUnix);

        var extra = new List<QuotaWindow>();
        if (ingest.ExtraWindows is not null)
        {
            var idx = 0;
            foreach (var w in ingest.ExtraWindows)
            {
                idx++;
                extra.Add(PaceCalculator.BuildWindow(
                    w.Id ?? $"extra_{idx}",
                    w.Label ?? $"Grupo {idx}",
                    w.UsedPercent,
                    w.RemainingPercent,
                    w.WindowDurationMins,
                    w.ResetsAtUnix,
                    nowUnix));
            }
        }

        return (primary, secondary, extra);
    }

    public static string SourceLabelFor(string source) => source switch
    {
        "official_rpc" => "Codex RPC oficial",
        "official_cli" => "CLI oficial",
        "passive_hook" => "Hook statusLine",
        "session_log" => "Logs de sesión",
        "browser_bridge" => "Puente navegador",
        "manual" => "Sincronización manual",
        "passive_activity" => "Actividad local",
        _ => "Sin conectar"
    };
}
