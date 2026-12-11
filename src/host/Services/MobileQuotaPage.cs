using System.Globalization;
using System.Net;
using ConsumeStation.Models;

namespace ConsumeStation.Services;

internal static class MobileQuotaPage
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    public static string Render(IReadOnlyList<ProviderSnapshot> providers, long nowUnix)
    {
        var cards = string.Join("\n", providers.Select(provider => RenderProvider(provider, nowUnix)));
        return $$"""
            <!doctype html>
            <html lang="es">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <meta http-equiv="refresh" content="60">
              <meta name="theme-color" content="#101522">
              <title>Consume Station</title>
              <style>
                :root {
                  color-scheme: dark;
                  background: #101522;
                  color: #f0f3f9;
                  font: 16px/1.5 system-ui, sans-serif;
                }
                body { margin: 0; }
                main { max-width: 62rem; margin: auto; padding: 1.5rem 1rem 2rem; }
                header { display: flex; gap: .75rem; align-items: center; justify-content: space-between; flex-wrap: wrap; margin-bottom: 1.25rem; }
                h1 { font-size: clamp(1.75rem, 5vw, 2.5rem); letter-spacing: -.04em; margin: 0; }
                h2 { font-size: 1.125rem; margin: 0; overflow-wrap: anywhere; }
                p { margin: 0; }
                small, .detail { color: #b7c3d6; }
                .refresh { color: #e5eeff; border: 1px solid #53627d; border-radius: .625rem; padding: .6rem .85rem; text-decoration: none; }
                .refresh:hover { background: #263247; }
                .refresh:focus-visible { outline: 2px solid #a7c7ff; outline-offset: 3px; }
                .cards { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 18rem), 1fr)); gap: .9rem; align-items: start; }
                section { background: #1a2233; border: 1px solid #344057; border-radius: .875rem; padding: 1rem; }
                .window { display: grid; gap: .45rem; border-top: 1px solid #344057; margin-top: .9rem; padding-top: .8rem; }
                .quota { display: flex; align-items: baseline; justify-content: space-between; gap: .65rem; }
                .quota span { overflow-wrap: anywhere; }
                strong { font-size: 1.4rem; font-variant-numeric: tabular-nums; white-space: nowrap; }
                progress { width: 100%; height: .45rem; border: 0; border-radius: 1rem; overflow: hidden; background: #344057; accent-color: var(--fill, #76dfbc); }
                progress::-webkit-progress-bar { background: #344057; }
                progress::-webkit-progress-value { background: var(--fill, #76dfbc); }
                progress::-moz-progress-bar { background: var(--fill, #76dfbc); }
                .low { --fill: #fda4af; }
                .expired { --fill: #a4b1c9; }
                .detail { font-size: .85rem; }
                .empty { margin-top: .8rem; }
              </style>
            </head>
            <body>
              <main>
                <header>
                  <div>
                    <h1>Consume Station</h1>
                    <p class="detail">Cuota restante por periodo</p>
                  </div>
                  <a class="refresh" href="">Actualizar vista</a>
                </header>
                <div class="cards">
                  {{cards}}
                </div>
              </main>
            </body>
            </html>
            """;
    }

    private static string RenderProvider(ProviderSnapshot provider, long nowUnix)
    {
        var windows = new[] { provider.PrimaryWindow, provider.SecondaryWindow }
            .Concat(provider.ExtraWindows)
            .OfType<QuotaWindow>()
            .Select(window => RenderWindow(window, nowUnix));
        var windowContent = string.Concat(windows);
        if (windowContent.Length == 0)
        {
            windowContent = """<p class="detail empty">Porcentaje de cuota aún no disponible.</p>""";
        }

        var status = provider.Status switch
        {
            "stale" => "Última lectura guardada",
            "error" => "Error al consultar el proveedor",
            "passive_only" => "Solo actividad detectada",
            "setup_needed" when provider.Source == "none" => "Esperando datos",
            "setup_needed" => "Configuración pendiente",
            _ => ""
        };
        var statusContent = status.Length > 0 ? $"<small>{status}</small>" : "";
        var fetchedAt = provider.Source != "none" ? RenderTime(provider.FetchedAtUnix) : "";
        var freshness = fetchedAt.Length > 0 ? $"<p class=\"detail\">Última lectura {fetchedAt}</p>" : "";
        return $"""
            <section>
              <h2>{WebUtility.HtmlEncode(provider.DisplayName)}</h2>
              {statusContent}
              {freshness}
              {windowContent}
            </section>
            """;
    }

    private static string RenderWindow(QuotaWindow window, long nowUnix)
    {
        var remaining = Math.Clamp(window.RemainingPercent, 0, 100);
        var label = WebUtility.HtmlEncode(window.Label);
        var percentage = remaining.ToString("0.#", Spanish);
        var progressValue = remaining.ToString("0.#", CultureInfo.InvariantCulture);
        var reset = RenderTime(window.ResetsAtUnix);
        var expired = reset.Length > 0 && window.ResetsAtUnix <= nowUnix;
        var resetText = reset.Length == 0 ? "Hora de reinicio pendiente"
            : expired ? $"Reinicio previsto {reset}. Cuota nueva pendiente de confirmar."
            : $"Se renueva {reset}";
        var tone = expired ? "expired" : remaining <= 15 ? "low" : "";
        return $"""
            <div class="window {tone}">
              <p class="quota"><span>{label}</span><strong>{percentage}%</strong></p>
              <progress max="100" value="{progressValue}" aria-label="{label}, cuota restante"></progress>
              <p class="detail">{resetText}</p>
            </div>
            """;
    }

    private static string RenderTime(long? unix)
    {
        if (unix is not (> 0 and <= 253402300799))
        {
            return "";
        }

        var local = DateTimeOffset.FromUnixTimeSeconds(unix.Value).ToLocalTime();
        return $"<time datetime=\"{local:O}\">{local.ToString("dd MMM, HH:mm", Spanish)} (UTC{local:zzz})</time>";
    }
}
