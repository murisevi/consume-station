using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using ConsumeStation.Models;
using ConsumeStation.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ConsumeStation.UI;

public sealed class FlyoutForm : Form
{
    private readonly QuotaCoordinator _coordinator;
    private readonly StateStore _store;
    private readonly bool _devMode;
    private readonly WebView2 _webView;
    private bool _webViewReady;
    private bool _uiReady;
    private DateTimeOffset _lastHiddenAt = DateTimeOffset.MinValue;

    public event Action? RequestQuit;
    public event Action<bool>? MiniPillToggled;

    public bool WasJustHidden => (DateTimeOffset.UtcNow - _lastHiddenAt) < TimeSpan.FromMilliseconds(260);

    public FlyoutForm(QuotaCoordinator coordinator, StateStore store, bool devMode)
    {
        _coordinator = coordinator;
        _store = store;
        _devMode = devMode;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(13, 15, 20);
        Size = new Size(424, 628);
        KeyPreview = true;

        _webView = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = Color.FromArgb(13, 15, 20)
        };
        Controls.Add(_webView);

        Load += async (_, _) => await InitializeWebViewAsync();
        Deactivate += (_, _) => HideFlyout();
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                HideFlyout();
            }
        };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= NativeMethods.WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        NativeMethods.ApplyWin11DarkRoundedStyle(Handle, smallCorners: false);
    }

    public void EnsureHandleCreated()
    {
        if (!IsHandleCreated)
        {
            CreateHandle();
        }
    }

    public async Task PrewarmAsync()
    {
        EnsureHandleCreated();
        await InitializeWebViewAsync();
    }

    private async Task InitializeWebViewAsync()
    {
        if (_webViewReady) return;
        _webViewReady = true;

        try
        {
            var userDataDir = Path.Combine(_store.BaseDir, "webview2");
            var env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
            await _webView.EnsureCoreWebView2Async(env);

            var core = _webView.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = _devMode;
            core.Settings.AreDevToolsEnabled = _devMode;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.WebMessageReceived += OnWebMessageReceived;

            if (_devMode)
            {
                core.Navigate("http://localhost:5173/");
            }
            else
            {
                var wwwroot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
                if (Directory.Exists(wwwroot))
                {
                    core.SetVirtualHostNameToFolderMapping(
                        "app.consume-station.local",
                        wwwroot,
                        CoreWebView2HostResourceAccessKind.Allow);
                    core.Navigate("https://app.consume-station.local/index.html");
                }
                else
                {
                    core.NavigateToString(
                        "<html><body style='background:#0d0f14;color:#e4e4e7;font-family:Segoe UI,sans-serif;padding:24px'>" +
                        "<h3>UI no compilada</h3><p>Ejecuta <code>scripts/build.ps1</code> para compilar el frontend en <code>wwwroot</code>.</p>" +
                        "</body></html>");
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"No se pudo iniciar WebView2: {ex.Message}",
                "Consume Station",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    public void ShowAnchored()
    {
        PositionNearTaskbar();
        if (!Visible)
        {
            Show();
        }
        Activate();
        NativeMethods.SetForegroundWindow(Handle);
        PushState(_coordinator.GetCurrentState());
    }

    public void HideFlyout()
    {
        if (!Visible) return;
        _lastHiddenAt = DateTimeOffset.UtcNow;
        Hide();
    }

    public void PushState(AppStatePayload payload)
    {
        if (!_uiReady || _webView.CoreWebView2 is null || IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(() => PushState(payload));
            return;
        }

        try
        {
            var envelope = new { type = "state", payload };
            _webView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(envelope, JsonDefaults.Options));
        }
        catch
        {
            // Ignore transient postMessage failures during shutdown.
        }
    }

    private void PushFeedback(bool ok, string message)
    {
        if (!_uiReady || _webView.CoreWebView2 is null || IsDisposed) return;
        if (InvokeRequired)
        {
            BeginInvoke(() => PushFeedback(ok, message));
            return;
        }

        try
        {
            var envelope = new { type = "toast", ok, message };
            _webView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(envelope, JsonDefaults.Options));
        }
        catch { }
    }

    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            var node = JsonNode.Parse(e.WebMessageAsJson);
            var type = node?["type"]?.GetValue<string>();
            if (string.IsNullOrEmpty(type)) return;

            switch (type)
            {
                case "ready":
                    _uiReady = true;
                    PushState(_coordinator.GetCurrentState());
                    break;

                case "refresh":
                    await _coordinator.RefreshAsync(force: true);
                    break;

                case "openUrl":
                {
                    var url = node?["url"]?.GetValue<string>();
                    if (!string.IsNullOrWhiteSpace(url) &&
                        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
                        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
                    {
                        Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
                    }
                    break;
                }

                case "copyText":
                {
                    var text = node?["text"]?.GetValue<string>();
                    var label = node?["label"]?.GetValue<string>() ?? "Copiado al portapapeles";
                    if (!string.IsNullOrEmpty(text))
                    {
                        Clipboard.SetText(text);
                        PushFeedback(true, label);
                    }
                    break;
                }

                case "toggleClaudeHook":
                {
                    var enable = node?["enable"]?.GetValue<bool>() ?? true;
                    var (ok, msg) = _coordinator.ToggleClaudeHook(enable);
                    PushFeedback(ok, msg);
                    break;
                }

                case "updateSettings":
                {
                    var data = node?["settings"];
                    if (data is JsonObject obj)
                    {
                        bool? pillChanged = null;
                        _coordinator.UpdateSettings(s =>
                        {
                            if (obj["autoStart"]?.GetValue<bool>() is bool a) s.AutoStart = a;
                            if (obj["enableNotifications"]?.GetValue<bool>() is bool n) s.EnableNotifications = n;
                            if (obj["showMiniPill"]?.GetValue<bool>() is bool p)
                            {
                                s.ShowMiniPill = p;
                                pillChanged = p;
                            }
                            if (obj["lowQuotaThresholdPercent"]?.GetValue<int>() is int low)
                            {
                                s.LowQuotaThresholdPercent = Math.Clamp(low, 5, 50);
                            }
                            if (obj.ContainsKey("customCodexPath"))
                            {
                                s.CustomCodexPath = obj["customCodexPath"]?.GetValue<string>();
                            }
                            if (obj.ContainsKey("customAgyPath"))
                            {
                                s.CustomAgyPath = obj["customAgyPath"]?.GetValue<string>();
                            }
                        });

                        if (pillChanged.HasValue)
                        {
                            MiniPillToggled?.Invoke(pillChanged.Value);
                        }
                    }
                    break;
                }

                case "submitManual":
                {
                    var payloadNode = node?["payload"];
                    if (payloadNode is not null)
                    {
                        var ingest = payloadNode.Deserialize<IngestPayload>(JsonDefaults.Options);
                        if (ingest is not null)
                        {
                            await _coordinator.SubmitManualSnapshotAsync(ingest);
                            PushFeedback(true, "Cuota sincronizada correctamente.");
                        }
                    }
                    break;
                }

                case "openFolder":
                {
                    var which = node?["which"]?.GetValue<string>() ?? "data";
                    var folder = which == "extension" ? _coordinator.BrowserExtensionPath : _store.BaseDir;
                    if (Directory.Exists(folder))
                    {
                        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
                    }
                    else
                    {
                        PushFeedback(false, $"Carpeta no encontrada: {folder}");
                    }
                    break;
                }

                case "launchAgyLogin":
                {
                    var agyPath = Providers.AntigravityProvider.FindAgyBinary(_coordinator.Settings.CustomAgyPath);
                    if (!string.IsNullOrEmpty(agyPath))
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = agyPath,
                            UseShellExecute = true
                        });
                        PushFeedback(true, "Se abrió `agy`. Inicia sesión con Google y luego pulsa Actualizar.");
                    }
                    else
                    {
                        PushFeedback(false, "No se encontró `agy.exe`.");
                    }
                    break;
                }

                case "hide":
                    HideFlyout();
                    break;

                case "quit":
                    RequestQuit?.Invoke();
                    break;
            }
        }
        catch (Exception ex)
        {
            PushFeedback(false, $"Error: {ex.Message}");
        }
    }

    private void PositionNearTaskbar()
    {
        var screen = Screen.FromPoint(Cursor.Position);
        var area = screen.WorkingArea;
        const int margin = 12;

        var width = Math.Min(Width, area.Width - margin * 2);
        var height = Math.Min(Height, area.Height - margin * 2);
        Size = new Size(width, height);

        var x = area.Right - Width - margin;
        var y = area.Bottom - Height - margin;
        Location = new Point(Math.Max(area.Left + margin, x), Math.Max(area.Top + margin, y));
    }
}
