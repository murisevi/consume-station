using System.Drawing.Drawing2D;
using ConsumeStation.Models;

namespace ConsumeStation.UI;

public sealed class MiniPillForm : Form
{
    private readonly Action _onToggleFlyout;
    private readonly Action<Point> _onPositionSaved;
    private IReadOnlyList<ProviderSnapshot> _providers = [];

    private bool _dragging;
    private Point _dragStartScreen;
    private Point _dragStartForm;
    private bool _movedDuringDrag;

    public MiniPillForm(Action onToggleFlyout, Action<Point> onPositionSaved)
    {
        _onToggleFlyout = onToggleFlyout;
        _onPositionSaved = onPositionSaved;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(17, 20, 28);
        Size = new Size(246, 36);
        Cursor = Cursors.Hand;

        MouseDown += OnMouseDownHandler;
        MouseMove += OnMouseMoveHandler;
        MouseUp += OnMouseUpHandler;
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
        NativeMethods.ApplyWin11DarkRoundedStyle(Handle, smallCorners: true);
    }

    public void RestorePosition(int savedX, int savedY)
    {
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        if (savedX >= area.Left && savedX + Width <= area.Right &&
            savedY >= area.Top && savedY + Height <= area.Bottom)
        {
            Location = new Point(savedX, savedY);
        }
        else
        {
            Location = new Point(area.Right - Width - 16, area.Bottom - Height - 12);
        }
    }

    public void UpdateProviders(IReadOnlyList<ProviderSnapshot> providers)
    {
        _providers = providers;
        if (IsHandleCreated && !IsDisposed)
        {
            if (InvokeRequired)
            {
                BeginInvoke(Invalidate);
            }
            else
            {
                Invalidate();
            }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        g.Clear(Color.FromArgb(17, 20, 28));

        var slots = new[]
        {
            (Id: ProviderIds.Codex, Short: "CX"),
            (Id: ProviderIds.Claude, Short: "CL"),
            (Id: ProviderIds.Antigravity, Short: "AG")
        };

        var slotWidth = Width / 3;
        using var labelFont = new Font("Segoe UI", 8.0f, FontStyle.Bold);
        using var pctFont = new Font("Segoe UI Semibold", 8.5f, FontStyle.Regular);
        using var labelBrush = new SolidBrush(Color.FromArgb(148, 163, 184));
        using var dividerPen = new Pen(Color.FromArgb(40, 48, 64), 1);

        for (var i = 0; i < slots.Length; i++)
        {
            var x = i * slotWidth;
            if (i > 0)
            {
                g.DrawLine(dividerPen, x, 7, x, Height - 7);
            }

            var snap = _providers.FirstOrDefault(p => p.ProviderId.Equals(slots[i].Id, StringComparison.OrdinalIgnoreCase));
            var primary = snap?.PrimaryWindow;

            var hasValue = primary is not null;
            var rem = primary is null ? 0.0 : (primary.Pace.Status == "renewed" ? 100.0 : primary.RemainingPercent);
            var color = hasValue ? DynamicTrayIcon.GetStatusColor(rem) : Color.FromArgb(100, 116, 139);

            // Status dot
            using var dotBrush = new SolidBrush(color);
            g.FillEllipse(dotBrush, x + 9, 12, 6, 6);

            // Short label
            g.DrawString(slots[i].Short, labelFont, labelBrush, x + 18, 8);

            // Percentage text
            var pctText = hasValue ? $"{rem:0}%" : "--";
            using var pctBrush = new SolidBrush(hasValue ? Color.FromArgb(241, 245, 249) : Color.FromArgb(100, 116, 139));
            g.DrawString(pctText, pctFont, pctBrush, x + 40, 7.5f);

            // Mini bottom bar
            const int barMargin = 9;
            var barW = slotWidth - barMargin * 2;
            var barY = Height - 7;
            using var trackBrush = new SolidBrush(Color.FromArgb(38, 46, 62));
            g.FillRectangle(trackBrush, x + barMargin, barY, barW, 3);

            if (hasValue)
            {
                var fillW = Math.Max(3, (int)Math.Round(barW * (Math.Clamp(rem, 0, 100) / 100.0)));
                g.FillRectangle(dotBrush, x + barMargin, barY, fillW, 3);
            }
        }
    }

    private void OnMouseDownHandler(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        _dragging = true;
        _movedDuringDrag = false;
        _dragStartScreen = Cursor.Position;
        _dragStartForm = Location;
    }

    private void OnMouseMoveHandler(object? sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        var current = Cursor.Position;
        var dx = current.X - _dragStartScreen.X;
        var dy = current.Y - _dragStartScreen.Y;
        if (Math.Abs(dx) > 4 || Math.Abs(dy) > 4)
        {
            _movedDuringDrag = true;
            Location = new Point(_dragStartForm.X + dx, _dragStartForm.Y + dy);
        }
    }

    private void OnMouseUpHandler(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        _dragging = false;
        if (_movedDuringDrag)
        {
            _onPositionSaved(Location);
        }
        else
        {
            _onToggleFlyout();
        }
    }
}
