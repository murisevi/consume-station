using ConsumeStation.Models;

namespace ConsumeStation.Services;

public static class PaceCalculator
{
    public static QuotaWindow BuildWindow(
        string id,
        string label,
        double? usedPercent,
        double? remainingPercent,
        int? windowDurationMins,
        long? resetsAtUnix,
        long nowUnix)
    {
        double used;
        double remaining;

        if (usedPercent.HasValue)
        {
            used = Math.Clamp(Math.Round(usedPercent.Value, 1), 0.0, 100.0);
            remaining = Math.Clamp(Math.Round(100.0 - used, 1), 0.0, 100.0);
        }
        else if (remainingPercent.HasValue)
        {
            remaining = Math.Clamp(Math.Round(remainingPercent.Value, 1), 0.0, 100.0);
            used = Math.Clamp(Math.Round(100.0 - remaining, 1), 0.0, 100.0);
        }
        else
        {
            used = 0.0;
            remaining = 100.0;
        }

        var pace = CalculatePace(remaining, windowDurationMins, resetsAtUnix, nowUnix);

        return new QuotaWindow
        {
            Id = id,
            Label = label,
            UsedPercent = used,
            RemainingPercent = remaining,
            WindowDurationMins = windowDurationMins,
            ResetsAtUnix = resetsAtUnix,
            Pace = pace
        };
    }

    public static PaceInfo CalculatePace(
        double remainingPercent,
        int? windowDurationMins,
        long? resetsAtUnix,
        long nowUnix)
    {
        if (resetsAtUnix.HasValue && resetsAtUnix.Value > 0 && nowUnix >= resetsAtUnix.Value)
        {
            return new PaceInfo
            {
                Status = "renewed",
                Label = "Renovado · confirmar",
                CycleRemainingPercent = 0,
                DeltaPercent = remainingPercent
            };
        }

        if (remainingPercent <= 15.0)
        {
            double? cyclePct = ComputeCycleRemainingPercent(windowDurationMins, resetsAtUnix, nowUnix);
            return new PaceInfo
            {
                Status = "critical",
                Label = remainingPercent <= 3.0 ? "Agotado" : "Cuota crítica",
                CycleRemainingPercent = cyclePct,
                DeltaPercent = cyclePct.HasValue ? Math.Round(remainingPercent - cyclePct.Value, 1) : null
            };
        }

        var cycleRemaining = ComputeCycleRemainingPercent(windowDurationMins, resetsAtUnix, nowUnix);
        if (!cycleRemaining.HasValue)
        {
            return new PaceInfo
            {
                Status = "on_track",
                Label = remainingPercent >= 60 ? "Holgado" : "Disponible"
            };
        }

        var delta = Math.Round(remainingPercent - cycleRemaining.Value, 1);

        if (delta < -18.0)
        {
            return new PaceInfo
            {
                Status = "fast",
                Label = "Ritmo alto",
                CycleRemainingPercent = cycleRemaining.Value,
                DeltaPercent = delta
            };
        }

        if (delta > 20.0 && cycleRemaining.Value < 45.0 && remainingPercent > 35.0)
        {
            return new PaceInfo
            {
                Status = "surplus",
                Label = "Excedente antes del reset",
                CycleRemainingPercent = cycleRemaining.Value,
                DeltaPercent = delta
            };
        }

        return new PaceInfo
        {
            Status = "on_track",
            Label = "Buen ritmo",
            CycleRemainingPercent = cycleRemaining.Value,
            DeltaPercent = delta
        };
    }

    public static ProviderSnapshot RecalculateSnapshotPace(ProviderSnapshot snapshot, long nowUnix)
    {
        var primary = snapshot.PrimaryWindow is null
            ? null
            : BuildWindow(
                snapshot.PrimaryWindow.Id,
                snapshot.PrimaryWindow.Label,
                snapshot.PrimaryWindow.UsedPercent,
                snapshot.PrimaryWindow.RemainingPercent,
                snapshot.PrimaryWindow.WindowDurationMins,
                snapshot.PrimaryWindow.ResetsAtUnix,
                nowUnix);

        var secondary = snapshot.SecondaryWindow is null
            ? null
            : BuildWindow(
                snapshot.SecondaryWindow.Id,
                snapshot.SecondaryWindow.Label,
                snapshot.SecondaryWindow.UsedPercent,
                snapshot.SecondaryWindow.RemainingPercent,
                snapshot.SecondaryWindow.WindowDurationMins,
                snapshot.SecondaryWindow.ResetsAtUnix,
                nowUnix);

        var extra = snapshot.ExtraWindows
            .Select(w => BuildWindow(w.Id, w.Label, w.UsedPercent, w.RemainingPercent, w.WindowDurationMins, w.ResetsAtUnix, nowUnix))
            .ToList();

        return snapshot with
        {
            PrimaryWindow = primary,
            SecondaryWindow = secondary,
            ExtraWindows = extra
        };
    }

    public static (string? ProviderId, string? Reason) RecommendBestProvider(
        IReadOnlyList<ProviderSnapshot> providers,
        long nowUnix)
    {
        ProviderSnapshot? best = null;
        double bestScore = double.NegativeInfinity;
        string? bestReason = null;

        foreach (var p in providers)
        {
            var primary = p.PrimaryWindow;
            if (primary is null)
            {
                continue;
            }

            // Treat expired resets as likely refreshed (optimistic 90% until confirmed),
            // but slightly below a confirmed live 95%+.
            var effectiveRemaining = primary.Pace.Status == "renewed"
                ? 90.0
                : primary.RemainingPercent;

            // Penalize if secondary (7d) window is almost exhausted.
            var secondaryFactor = 1.0;
            if (p.SecondaryWindow is { } sec && sec.Pace.Status != "renewed" && sec.RemainingPercent < 15.0)
            {
                secondaryFactor = 0.35;
            }

            // Small bonus when a provider has usable surplus before an upcoming reset
            // so the user takes advantage of expiring quota.
            var surplusBonus = primary.Pace.Status == "surplus" ? 12.0 : 0.0;

            // Slight staleness penalty if data is older than 6 hours.
            var ageSecs = Math.Max(0, nowUnix - p.FetchedAtUnix);
            var stalePenalty = ageSecs > 21600 ? 10.0 : 0.0;

            var score = (effectiveRemaining * secondaryFactor) + surplusBonus - stalePenalty;
            if (score > bestScore)
            {
                bestScore = score;
                best = p;
                bestReason = primary.Pace.Status switch
                {
                    "surplus" => $"{p.DisplayName}: {primary.RemainingPercent:0}% libre con reset pronto",
                    "renewed" => $"{p.DisplayName}: ciclo renovado (pendiente confirmar)",
                    _ => $"{p.DisplayName}: {primary.RemainingPercent:0}% disponible en ventana actual"
                };
            }
        }

        return best is null ? (null, null) : (best.ProviderId, bestReason);
    }

    private static double? ComputeCycleRemainingPercent(int? windowDurationMins, long? resetsAtUnix, long nowUnix)
    {
        if (!windowDurationMins.HasValue || windowDurationMins.Value <= 0 || !resetsAtUnix.HasValue || resetsAtUnix.Value <= 0)
        {
            return null;
        }

        var totalSeconds = windowDurationMins.Value * 60.0;
        var remainingSeconds = Math.Clamp(resetsAtUnix.Value - nowUnix, 0.0, totalSeconds);
        return Math.Round((remainingSeconds / totalSeconds) * 100.0, 1);
    }
}
