using System.Windows.Threading;
using NoteShot.Models;
using NoteShot.ViewModels;
using NoteShot.Views;

namespace NoteShot.Services;

/// <summary>
/// キャプチャ完了通知および警告・エラー通知の表示を管理するサービスインターフェースです。
/// </summary>
public interface INotificationService : IDisposable
{
    /// <summary>
    /// キャプチャ完了を知らせる通知を表示します。
    /// </summary>
    /// <param name="result">完了したキャプチャ結果。</param>
    void ShowCaptureCompleted(CaptureResult result);

    /// <summary>
    /// 警告またはエラーを知らせるアラート通知を表示します。
    /// </summary>
    /// <param name="notification">表示するアラート通知内容。</param>
    void ShowAlert(AlertNotification notification);
}

/// <summary>
/// 画面右下へ控えめなプレビュー付き <see cref="ToastWindow"/> を表示する通知サービスです。
/// </summary>
public sealed class ToastNotificationService : INotificationService
{
    private readonly DpiCoordinateService _dpiCoordinateService;
    private readonly IClipboardService _clipboardService;
    private readonly IExternalLauncherService _externalLauncherService;
    private ToastWindow? _currentToast;
    private bool _disposed;

    /// <summary>
    /// <see cref="ToastNotificationService"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="dpiCoordinateService">モニターおよび DPI 情報を提供するサービス。</param>
    /// <param name="clipboardService">クリップボード操作サービス。</param>
    /// <param name="externalLauncherService">外部ブラウザ・ビューアー起動サービス。</param>
    public ToastNotificationService(
        DpiCoordinateService dpiCoordinateService,
        IClipboardService clipboardService,
        IExternalLauncherService externalLauncherService)
    {
        _dpiCoordinateService = dpiCoordinateService ?? throw new ArgumentNullException(nameof(dpiCoordinateService));
        _clipboardService = clipboardService ?? throw new ArgumentNullException(nameof(clipboardService));
        _externalLauncherService = externalLauncherService ?? throw new ArgumentNullException(nameof(externalLauncherService));
    }

    /// <inheritdoc />
    public void ShowCaptureCompleted(CaptureResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (_disposed)
        {
            return;
        }

        Dispatcher? dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => ShowToastCore(result));
            return;
        }

        ShowToastCore(result);
    }

    /// <inheritdoc />
    public void ShowAlert(AlertNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        if (_disposed)
        {
            return;
        }

        Dispatcher? dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => ShowAlertCore(notification));
            return;
        }

        ShowAlertCore(notification);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CloseCurrentToast();
    }

    private void ShowToastCore(CaptureResult result)
    {
        var viewModel = new ToastViewModel(result, _clipboardService, _externalLauncherService);
        ShowToastWindow(viewModel);
    }

    private void ShowAlertCore(AlertNotification notification)
    {
        var viewModel = new ToastViewModel(notification);
        ShowToastWindow(viewModel);
    }

    private void ShowToastWindow(ToastViewModel viewModel)
    {
        if (_disposed)
        {
            return;
        }

        CloseCurrentToast();

        MonitorInfo? targetMonitor = ResolveTargetMonitor();
        if (targetMonitor is null)
        {
            return;
        }

        var toast = new ToastWindow(viewModel, targetMonitor);
        toast.Closed += OnToastClosed;
        _currentToast = toast;
        toast.Show();
    }

    private MonitorInfo? ResolveTargetMonitor()
    {
        if (_dpiCoordinateService.GetCursorMonitor() is { } cursorMonitor)
        {
            return cursorMonitor;
        }

        IReadOnlyList<MonitorInfo> monitors = _dpiCoordinateService.GetMonitors();
        return monitors.FirstOrDefault(static m => m.IsPrimary) ?? monitors.FirstOrDefault();
    }

    private void CloseCurrentToast()
    {
        if (_currentToast is null)
        {
            return;
        }

        ToastWindow previous = _currentToast;
        _currentToast = null;
        previous.Closed -= OnToastClosed;
        previous.CloseImmediately();
    }

    private void OnToastClosed(object? sender, EventArgs e)
    {
        if (sender is ToastWindow closedToast)
        {
            closedToast.Closed -= OnToastClosed;
            if (ReferenceEquals(_currentToast, closedToast))
            {
                _currentToast = null;
            }
        }
    }
}
