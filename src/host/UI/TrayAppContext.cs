using System.Diagnostics;
using ConsumeStation.Models;
using ConsumeStation.Services;

namespace ConsumeStation.UI;

public sealed class TrayAppContext : ApplicationContext
{
    private const int HotkeyId = 0x4353; // "CS"
    private readonly QuotaCoordinator _coordinator;
    private readonly StateStore _store;
    private readonly NotifyIcon _trayIcon;
    private readonly FlyoutForm _flyout;
    private readonly MiniPillForm _miniPill;
    private readonly HotkeyMessageWindow _hotkeyWindow;
    private readonly ToolStripMenuItem _miniPillMenuItem;
    private readonly ToolStripMenuItem _autoStartMenuItem;
    private Icon? _currentIcon;

    public TrayAppContext(QuotaCoordinator coordinator, StateStore store, bool devMode, bool openOnStart)
    {
        _coordinator = coordinator;
        _store = store;

        _flyout = new FlyoutForm(_coordinator, _store, devMode);
        _flyout.RequestQuit += ExitApplication;
        _flyout.MiniPillToggled += SetMiniPillVisible;

        _miniPill = new MiniPillForm(
            ToggleFlyout,
            pos => _coordinator.UpdateSettings(s =>
            {
                s.MiniPillX = pos.X;
                s.MiniPillY = pos.Y;
            }));
        _miniPill.RestorePosition(_coordinator.Settings.MiniPillX, _coordinator.Settings.MiniPillY);

        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir Consume Station (Alt+Q)", null, (_, _) => ToggleFlyout());
        menu.Items.Add("Actualizar ahora", null, (_, _) => _ = _coordinator.RefreshAsync(force: true));
        menu.Items.Add(new ToolStripSeparator());

        _miniPillMenuItem = new ToolStripMenuItem("Mostrar Mini-Pill flotante")
        {
            CheckOnClick = true,
            Checked = _coordinator.Settings.ShowMiniPill
        };
        _miniPillMenuItem.Click += (_, _) =>
        {
            var next = _miniPillMenuItem.Checked;
            _coordinator.UpdateSettings(s => s.ShowMiniPill = next);
            SetMiniPillVisible(next);
        };
        menu.Items.Add(_miniPillMenuItem);

        _autoStartMenuItem = new ToolStripMenuItem("Iniciar con Windows")
        {
            CheckOnClick = true,
            Checked = _coordinator.Settings.AutoStart
        };
        _autoStartMenuItem.Click += (_, _) =>
        {
            var next = _autoStartMenuItem.Checked;
            _coordinator.UpdateSettings(s => s.AutoStart = next);
        };
        menu.Items.Add(_autoStartMenuItem);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Abrir carpeta de datos", null, (_, _) =>
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_store.BaseDir}\"") { UseShellExecute = true });
        });
        menu.Items.Add("Salir", null, (_, _) => ExitApplication());

        _currentIcon = DynamicTrayIcon.Render(_coordinator.GetCurrentState().Providers);
        _trayIcon = new NotifyIcon
        {
            Icon = _currentIcon,
            Text = "Consume Station (Alt+Q)",
            Visible = true,
            ContextMenuStrip = menu
        };

        _trayIcon.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ToggleFlyout();
            }
        };

        _hotkeyWindow = new HotkeyMessageWindow(ToggleFlyout);
        NativeMethods.RegisterHotKey(
            _hotkeyWindow.Handle,
            HotkeyId,
            NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT,
            (uint)Keys.Q);

        _coordinator.StateChanged += OnStateChanged;
        _coordinator.NotificationRaised += OnNotificationRaised;

        if (_coordinator.Settings.ShowMiniPill)
        {
            _miniPill.Show();
        }

        _flyout.EnsureHandleCreated();
        _coordinator.Start();
        _ = _flyout.PrewarmAsync().ContinueWith(_ =>
        {
            if (openOnStart && !_flyout.IsDisposed && _flyout.IsHandleCreated)
            {
                _flyout.BeginInvoke(() => _flyout.ShowAnchored());
            }
        });
    }

    private void ToggleFlyout()
    {
        if (_flyout.Visible)
        {
            _flyout.HideFlyout();
        }
        else if (!_flyout.WasJustHidden)
        {
            _flyout.ShowAnchored();
        }
    }

    private void SetMiniPillVisible(bool show)
    {
        if (_miniPill.IsDisposed) return;
        if (_miniPill.InvokeRequired)
        {
            _miniPill.BeginInvoke(() => SetMiniPillVisible(show));
            return;
        }

        _miniPillMenuItem.Checked = show;
        if (show)
        {
            _miniPill.Show();
        }
        else
        {
            _miniPill.Hide();
        }
    }

    private void OnStateChanged(AppStatePayload state)
    {
        if (_flyout.IsDisposed || !_flyout.IsHandleCreated) return;

        void UpdateUi()
        {
            if (_flyout.IsDisposed) return;
            _flyout.PushState(state);
            _miniPill.UpdateProviders(state.Providers);
            _miniPillMenuItem.Checked = state.Settings.ShowMiniPill;
            _autoStartMenuItem.Checked = state.Settings.AutoStart;

            var nextIcon = DynamicTrayIcon.Render(state.Providers);
            var oldIcon = _currentIcon;
            _currentIcon = nextIcon;
            _trayIcon.Icon = nextIcon;
            oldIcon?.Dispose();

            _trayIcon.Text = BuildTrayTooltip(state.Providers);
        }

        if (_flyout.InvokeRequired)
        {
            _flyout.BeginInvoke(UpdateUi);
        }
        else
        {
            UpdateUi();
        }
    }

    private void OnNotificationRaised(QuotaNotification notification)
    {
        if (_flyout.IsDisposed || !_flyout.IsHandleCreated) return;

        void ShowBalloon()
        {
            _trayIcon.BalloonTipTitle = notification.Title;
            _trayIcon.BalloonTipText = notification.Body;
            _trayIcon.BalloonTipIcon = notification.IsUrgent ? ToolTipIcon.Warning : ToolTipIcon.Info;
            _trayIcon.ShowBalloonTip(5000);
        }

        if (_flyout.InvokeRequired)
        {
            _flyout.BeginInvoke(ShowBalloon);
        }
        else
        {
            ShowBalloon();
        }
    }

    private static string BuildTrayTooltip(IReadOnlyList<ProviderSnapshot> providers)
    {
        // Windows NotifyIcon.Text is capped at 127 characters.
        var parts = new List<string> { "Consume Station (Alt+Q)" };
        foreach (var p in providers)
        {
            var shortName = p.ProviderId switch
            {
                ProviderIds.Codex => "Codex",
                ProviderIds.Claude => "Claude",
                ProviderIds.Antigravity => "AGY",
                _ => p.DisplayName
            };

            var val = p.PrimaryWindow is { } w
                ? (w.Pace.Status == "renewed" ? "Renovado" : $"{w.RemainingPercent:0}%")
                : "--";
            parts.Add($"{shortName}: {val}");
        }

        var text = string.Join("\n", parts);
        return text.Length <= 127 ? text : text[..127];
    }

    private void ExitApplication()
    {
        NativeMethods.UnregisterHotKey(_hotkeyWindow.Handle, HotkeyId);
        _hotkeyWindow.DestroyHandle();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _currentIcon?.Dispose();
        _coordinator.Dispose();
        _miniPill.Close();
        _flyout.Close();
        ExitThread();
    }

    private sealed class HotkeyMessageWindow : NativeWindow
    {
        private readonly Action _onHotkey;

        public HotkeyMessageWindow(Action onHotkey)
        {
            _onHotkey = onHotkey;
            CreateHandle(new CreateParams());
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
            {
                _onHotkey();
                return;
            }
            base.WndProc(ref m);
        }
    }
}
