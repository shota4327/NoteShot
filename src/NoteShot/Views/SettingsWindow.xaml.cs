using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using NoteShot.Models;
using NoteShot.Services;
using NoteShot.ViewModels;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfMessageBox = System.Windows.MessageBox;
using WpfTextBox = System.Windows.Controls.TextBox;
using AppCaptureMode = NoteShot.Models.CaptureMode;

namespace NoteShot.Views;

/// <summary>
/// NoteShot の各種設定をカスタマイズする設定ウィンドウのコードビハインドです。
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _viewModel;

    /// <summary>
    /// <see cref="SettingsWindow"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="viewModel">設定画面 ViewModel。</param>
    public SettingsWindow(SettingsViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = _viewModel;

        _viewModel.CloseRequested += OnCloseRequested;
        _viewModel.BrowseSaveDirectoryRequested += OnBrowseSaveDirectoryRequested;
    }

    /// <summary>
    /// 設定画面の表示カテゴリを指定されたカテゴリへ切り替えます。
    /// </summary>
    /// <param name="category">切り替え先のカテゴリ。</param>
    public void SelectCategory(SettingsCategory category)
    {
        _viewModel.SelectCategory(category);
    }

    /// <summary>
    /// ワークスペース側など外部から変更された QR コード自動読み取り設定を画面へ同期します。
    /// </summary>
    /// <param name="enabled">最新の有効状態。</param>
    public void SyncQrAutoRead(bool enabled)
    {
        _viewModel.EnableQrAutoRead = enabled;
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        _viewModel.CloseRequested -= OnCloseRequested;
        _viewModel.BrowseSaveDirectoryRequested -= OnBrowseSaveDirectoryRequested;
        base.OnClosed(e);
    }

    private void OnBrowseSaveDirectoryRequested(object? sender, EventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "スクリーンショットの保存先フォルダを選択"
        };

        string currentPath = _viewModel.ResolvedSaveDirectoryPreview;
        if (Directory.Exists(currentPath))
        {
            dialog.InitialDirectory = currentPath;
        }

        if (dialog.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            _viewModel.SaveDirectory = dialog.FolderName;
        }
    }

    private void OnHotkeyTextBoxPreviewKeyDown(object sender, WpfKeyEventArgs e)
    {
        HandleHotkeyKeyInput(sender, e);
    }

    private void OnHotkeyTextBoxPreviewKeyUp(object sender, WpfKeyEventArgs e)
    {
        // PrintScreen は WPF 仕様上 KeyDown ではなく KeyUp で通知されるためここで捕捉する
        Key actualKey = e.Key == Key.System ? e.SystemKey : e.Key;
        if (actualKey == Key.Snapshot)
        {
            HandleHotkeyKeyInput(sender, e);
        }
    }

    private void HandleHotkeyKeyInput(object sender, WpfKeyEventArgs e)
    {
        if (sender is not WpfTextBox { Tag: AppCaptureMode mode })
        {
            return;
        }

        Key actualKey = e.Key == Key.System ? e.SystemKey : e.Key;
        if (actualKey == Key.Tab)
        {
            return;
        }

        if (actualKey == Key.Escape)
        {
            Keyboard.ClearFocus();
            e.Handled = true;
            return;
        }

        e.Handled = true;

        bool isWinDown = Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin);
        if (HotkeyKeyInputConverter.TryCreateGesture(
            e.Key,
            e.SystemKey,
            Keyboard.Modifiers,
            out HotkeyGesture gesture,
            isWinDown))
        {
            _viewModel.UpdateHotkey(mode, HotkeyParser.Format(gesture));
        }
    }

    private void OnCloseRequested(object? sender, bool saved)
    {
        if (saved && !string.IsNullOrWhiteSpace(_viewModel.WarningMessage))
        {
            WpfMessageBox.Show(
                this,
                _viewModel.WarningMessage,
                "NoteShot 設定",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        Close();
    }
}
