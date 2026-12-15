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
    private readonly Forms.ToolStripMenuItem _captureActiveWindowMenuItem;
    private readonly Forms.ToolStripMenuItem _captureFullScreenMenuItem;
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
    /// ユーザーがアクティブウィンドウキャプチャメニューを選択したときに発生します。
    /// </summary>
    public event EventHandler? CaptureActiveWindowRequested;

    /// <summary>
    /// ユーザーが全画面キャプチャメニューを選択したときに発生します。
    /// </summary>
    public event EventHandler? CaptureFullScreenRequested;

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
    /// <param name="initialHotkeys">初期表示するホットキー設定（省略時は既定ホットキーを使用）。</param>
    /// <param name="initialDelaySeconds">初期の遅延キャプチャ待機秒数。</param>
    public TrayIconService(
        HotkeySettings? initialHotkeys = null,
        int initialDelaySeconds = AppSettings.DefaultDelaySeconds)
    {
        _icon = LoadTrayIcon(out _ownsIcon);

        _captureRegionMenuItem = CreateMenuItem("領域を選択して撮影", OnCaptureRegionMenuItemClick);
        _captureActiveWindowMenuItem = CreateMenuItem("アクティブウィンドウを撮影", OnCaptureActiveWindowMenuItemClick);
        _captureFullScreenMenuItem = CreateMenuItem("全画面を撮影", OnCaptureFullScreenMenuItemClick);
        _captureLastRegionMenuItem = CreateMenuItem("前回と同じ領域を再撮影", OnCaptureLastRegionMenuItemClick);
        _captureDelayedMenuItem = CreateDelayedCaptureMenuItem();

        _showMenuItem = CreateMenuItem("ワークスペースを表示", OnShowMenuItemClick);
        _boldMenuFont = new Drawing.Font(_showMenuItem.Font, Drawing.FontStyle.Bold);
        _showMenuItem.Font = _boldMenuFont;

        _settingsMenuItem = CreateMenuItem("設定...", OnSettingsMenuItemClick);
        _exitMenuItem = CreateMenuItem("終了", OnExitMenuItemClick);

        _contextMenu = BuildContextMenu();
        UpdateShortcuts(initialHotkeys ?? HotkeySettings.CreateDefault(), initialDelaySeconds);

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
    /// トレイコンテキストメニュー各項目に表示するショートカットキー表記を最新設定で更新します。
    /// </summary>
    /// <param name="hotkeys">最新のホットキー設定。</param>
    /// <param name="delaySeconds">現在設定されている遅延キャプチャ待機秒数。</param>
    public void UpdateShortcuts(HotkeySettings hotkeys, int delaySeconds = AppSettings.DefaultDelaySeconds)
    {
        ArgumentNullException.ThrowIfNull(hotkeys);

        if (_disposed)
        {
            return;
        }

        IReadOnlyDictionary<CaptureMode, string> shortcuts = TrayMenuShortcutFormatter.BuildShortcutDisplayMap(hotkeys);

        _captureRegionMenuItem.ShortcutKeyDisplayString = ToShortcutDisplayString(shortcuts[CaptureMode.Region]);
        _captureActiveWindowMenuItem.ShortcutKeyDisplayString = ToShortcutDisplayString(shortcuts[CaptureMode.ActiveWindow]);
        _captureFullScreenMenuItem.ShortcutKeyDisplayString = ToShortcutDisplayString(shortcuts[CaptureMode.FullScreen]);
        _captureLastRegionMenuItem.ShortcutKeyDisplayString = ToShortcutDisplayString(shortcuts[CaptureMode.LastRegion]);
        _showMenuItem.ShortcutKeyDisplayString = ToShortcutDisplayString(shortcuts[CaptureMode.OpenWorkspace]);

        string delayedShortcut = shortcuts[CaptureMode.DelayedCapture];
        _captureDelayedMenuItem.ShortcutKeyDisplayString = ToShortcutDisplayString(delayedShortcut);
        _captureDelayedMenuItem.Text = TrayMenuShortcutFormatter.FormatDelayedMenuText(delayedShortcut);

        int normalizedDelay = AppSettings.NormalizeDelaySeconds(delaySeconds);
        foreach (Forms.ToolStripMenuItem subItem in _delaySubMenuItems)
        {
            bool isDefaultDelay = subItem.Tag is int seconds && seconds == normalizedDelay;
            subItem.ShortcutKeyDisplayString = isDefaultDelay ? ToShortcutDisplayString(delayedShortcut) : null;
        }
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
        _captureActiveWindowMenuItem.Click -= OnCaptureActiveWindowMenuItemClick;
        _captureFullScreenMenuItem.Click -= OnCaptureFullScreenMenuItemClick;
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

    private static Forms.ToolStripMenuItem CreateMenuItem(string text, EventHandler clickHandler)
    {
        var item = new Forms.ToolStripMenuItem(text);
        item.Click += clickHandler;
        return item;
    }

    private static string? ToShortcutDisplayString(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private Forms.ToolStripMenuItem CreateDelayedCaptureMenuItem()
    {
        var delayedItem = new Forms.ToolStripMenuItem(TrayMenuShortcutFormatter.DelayedCaptureMenuBaseText);
        foreach (int seconds in AppSettings.AllowedDelaySeconds)
        {
            var subItem = new Forms.ToolStripMenuItem($"{seconds}秒後にキャプチャ")
            {
                Tag = seconds
            };
            subItem.Click += OnCaptureDelayedSubMenuItemClick;
            _delaySubMenuItems.Add(subItem);
            delayedItem.DropDownItems.Add(subItem);
        }

        return delayedItem;
    }

    private Forms.ContextMenuStrip BuildContextMenu()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(_captureRegionMenuItem);
        menu.Items.Add(_captureActiveWindowMenuItem);
        menu.Items.Add(_captureFullScreenMenuItem);
        menu.Items.Add(_captureLastRegionMenuItem);
        menu.Items.Add(_captureDelayedMenuItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(_showMenuItem);
        menu.Items.Add(_settingsMenuItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(_exitMenuItem);
        return menu;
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

    private void OnCaptureActiveWindowMenuItemClick(object? sender, EventArgs e)
    {
        CaptureActiveWindowRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnCaptureFullScreenMenuItemClick(object? sender, EventArgs e)
    {
        CaptureFullScreenRequested?.Invoke(this, EventArgs.Empty);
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
