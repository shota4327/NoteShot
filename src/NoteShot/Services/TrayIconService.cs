using System.IO;
using System.Windows.Resources;
using NoteShot.Models;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using WpfApplication = System.Windows.Application;

namespace NoteShot.Services;

/// <summary>
/// Windows タスクトレイアイコン（NotifyIcon）およびコンテキストメニューを管理するサービスです。
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private const string TrayIconResourceUri = "pack://application:,,,/Assets/icon.ico";

    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Forms.ContextMenuStrip _contextMenu;
    private readonly Forms.ToolStripMenuItem _captureRegionMenuItem;
    private readonly Forms.ToolStripMenuItem _captureLastRegionMenuItem;
    private readonly Forms.ToolStripMenuItem _captureDelayedMenuItem;
    private readonly List<Forms.ToolStripMenuItem> _delaySubMenuItems = [];
    private readonly Forms.ToolStripMenuItem _showMenuItem;
    private readonly Forms.ToolStripMenuItem _settingsMenuItem;
    private readonly Forms.ToolStripMenuItem _exitMenuItem;
    private readonly Drawing.Font _boldMenuFont;
    private readonly Drawing.Icon _icon;
    private readonly bool _ownsIcon;
    private bool _disposed;

    /// <summary>
    /// ユーザーがウィンドウ表示メニューを選択したときに発生します。
    /// </summary>
    public event EventHandler? ShowWindowRequested;

    /// <summary>
    /// ユーザーがトレイアイコンを左クリックしてワークスペースの開閉トグルを要求したときに発生します。
    /// </summary>
    public event EventHandler? ToggleWorkspaceRequested;

    /// <summary>
    /// ユーザーが領域指定キャプチャメニューを選択したときに発生します。
    /// </summary>
    public event EventHandler? CaptureRegionRequested;

    /// <summary>
    /// ユーザーが前回領域の再撮影メニューを選択したときに発生します。
    /// </summary>
    public event EventHandler? CaptureLastRegionRequested;

    /// <summary>
    /// ユーザーが遅延キャプチャメニューから待機秒数（3 / 5 / 10 秒）を選択したときに発生します。
    /// </summary>
    public event EventHandler<int>? CaptureDelayedRequested;

    /// <summary>
    /// ユーザーが設定メニューを選択したときに発生します。
    /// </summary>
    public event EventHandler? OpenSettingsRequested;

    /// <summary>
    /// ユーザーが終了メニューを選択したときに発生します。
    /// </summary>
    public event EventHandler? ExitRequested;

    /// <summary>
    /// タスクトレイアイコンおよびコンテキストメニューを初期化し、常駐表示を開始します。
    /// </summary>
    public TrayIconService()
    {
        _icon = LoadTrayIcon(out _ownsIcon);

        _captureRegionMenuItem = new Forms.ToolStripMenuItem("領域を選択して撮影");
        _captureRegionMenuItem.Click += OnCaptureRegionMenuItemClick;

        _captureLastRegionMenuItem = new Forms.ToolStripMenuItem("前回と同じ領域を再撮影");
        _captureLastRegionMenuItem.Click += OnCaptureLastRegionMenuItemClick;

        _captureDelayedMenuItem = new Forms.ToolStripMenuItem("遅延キャプチャ");
        foreach (int seconds in AppSettings.AllowedDelaySeconds)
        {
            var subItem = new Forms.ToolStripMenuItem($"{seconds}秒後にキャプチャ")
            {
                Tag = seconds
            };
            subItem.Click += OnCaptureDelayedSubMenuItemClick;
            _delaySubMenuItems.Add(subItem);
            _captureDelayedMenuItem.DropDownItems.Add(subItem);
        }

        _showMenuItem = new Forms.ToolStripMenuItem("ワークスペースを表示");
        _boldMenuFont = new Drawing.Font(_showMenuItem.Font, Drawing.FontStyle.Bold);
        _showMenuItem.Font = _boldMenuFont;
        _showMenuItem.Click += OnShowMenuItemClick;

        _settingsMenuItem = new Forms.ToolStripMenuItem("設定...");
        _settingsMenuItem.Click += OnSettingsMenuItemClick;

        _exitMenuItem = new Forms.ToolStripMenuItem("終了");
        _exitMenuItem.Click += OnExitMenuItemClick;

        _contextMenu = new Forms.ContextMenuStrip();
        _contextMenu.Items.Add(_captureRegionMenuItem);
        _contextMenu.Items.Add(_captureLastRegionMenuItem);
        _contextMenu.Items.Add(_captureDelayedMenuItem);
        _contextMenu.Items.Add(new Forms.ToolStripSeparator());
        _contextMenu.Items.Add(_showMenuItem);
        _contextMenu.Items.Add(_settingsMenuItem);
        _contextMenu.Items.Add(new Forms.ToolStripSeparator());
        _contextMenu.Items.Add(_exitMenuItem);

        _notifyIcon = new Forms.NotifyIcon
        {
            Text = "NoteShot",
            Icon = _icon,
            ContextMenuStrip = _contextMenu,
            Visible = true
        };
        _notifyIcon.MouseClick += OnTrayIconMouseClick;
    }

    /// <summary>
    /// トレイアイコンを非表示にし、関連するすべての WinForms / GDI リソースを解放します。
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        _notifyIcon.MouseClick -= OnTrayIconMouseClick;
        _captureRegionMenuItem.Click -= OnCaptureRegionMenuItemClick;
        _captureLastRegionMenuItem.Click -= OnCaptureLastRegionMenuItemClick;
        foreach (Forms.ToolStripMenuItem subItem in _delaySubMenuItems)
        {
            subItem.Click -= OnCaptureDelayedSubMenuItemClick;
        }
        _showMenuItem.Click -= OnShowMenuItemClick;
        _settingsMenuItem.Click -= OnSettingsMenuItemClick;
        _exitMenuItem.Click -= OnExitMenuItemClick;

        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip = null;
        _notifyIcon.Dispose();

        _contextMenu.Dispose();
        _boldMenuFont.Dispose();

        if (_ownsIcon)
        {
            _icon.Dispose();
        }
    }

    private static Drawing.Icon LoadTrayIcon(out bool ownsIcon)
    {
        try
        {
            var uri = new Uri(TrayIconResourceUri, UriKind.Absolute);
            StreamResourceInfo? resourceInfo = WpfApplication.GetResourceStream(uri);
            if (resourceInfo?.Stream is not null)
            {
                using Stream stream = resourceInfo.Stream;
                ownsIcon = true;
                return new Drawing.Icon(stream);
            }
        }
        catch
        {
            // リソース読み込み失敗時はシステム既定アイコンへフォールバックする
        }

        ownsIcon = false;
        return Drawing.SystemIcons.Application;
    }

    private void OnTrayIconMouseClick(object? sender, Forms.MouseEventArgs e)
    {
        if (e.Button == Forms.MouseButtons.Left)
        {
            if (ToggleWorkspaceRequested is not null)
            {
                ToggleWorkspaceRequested.Invoke(this, EventArgs.Empty);
            }
            else
            {
                ShowWindowRequested?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private void OnCaptureRegionMenuItemClick(object? sender, EventArgs e)
    {
        CaptureRegionRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnCaptureLastRegionMenuItemClick(object? sender, EventArgs e)
    {
        CaptureLastRegionRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnCaptureDelayedSubMenuItemClick(object? sender, EventArgs e)
    {
        if (sender is Forms.ToolStripMenuItem { Tag: int seconds })
        {
            CaptureDelayedRequested?.Invoke(this, seconds);
        }
    }

    private void OnShowMenuItemClick(object? sender, EventArgs e)
    {
        ShowWindowRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnSettingsMenuItemClick(object? sender, EventArgs e)
    {
        OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnExitMenuItemClick(object? sender, EventArgs e)
    {
        ExitRequested?.Invoke(this, EventArgs.Empty);
    }
}
