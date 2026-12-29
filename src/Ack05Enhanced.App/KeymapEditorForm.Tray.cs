using Ack05Enhanced.Windows;

namespace Ack05Enhanced.App;

public sealed partial class KeymapEditorForm
{
    private readonly NotifyIcon _trayIcon = new();
    private readonly ToolStripMenuItem _trayStatus = new() { Enabled = false };
    private FormWindowState _restoreState = FormWindowState.Normal;

    private void InitializeTray()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(_trayStatus);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("&Open editor", null, (_, _) => RestoreEditor());
        var output = menu.Items.Add("Turn output &on", null, async (_, _) => await ToggleLiveAsync());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("&Quit", null, (_, _) => Close());
        menu.Opening += (_, e) =>
        {
            e.Cancel = _closing || !Enabled || !_live.Enabled;
            output.Text = _liveRuntime.IsActive ? "Turn output o&ff" : "Turn output &on";
        };

        var icon = new Icon(typeof(KeymapEditorForm), "Ack05.ico");
        _trayIcon.Icon = icon;
        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && !_closing && Enabled)
            {
                RestoreEditor();
            }
        };
        SetOutputState(Ack05LiveState.Stopped);
        Shown += (_, _) =>
        {
            _trayIcon.Visible = true;
            UpdateTrayWindowState();
            Resize += (_, _) => UpdateTrayWindowState();
        };
        Disposed += (_, _) =>
        {
            _trayIcon.Dispose();
            menu.Dispose();
            icon.Dispose();
        };
    }

    private void UpdateTrayWindowState()
    {
        if (WindowState == FormWindowState.Minimized)
        {
            Hide();
        }
        else
        {
            _restoreState = WindowState;
        }
    }

    private void RestoreEditor()
    {
        // Show can reapply the native window's minimized state.
        Show();
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = _restoreState;
        }

        Activate();
    }
}
