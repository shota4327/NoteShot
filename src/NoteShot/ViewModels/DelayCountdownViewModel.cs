using CommunityToolkit.Mvvm.ComponentModel;

namespace NoteShot.ViewModels;

/// <summary>
/// 遅延キャプチャ中のカウントダウンバッジ表示状態を管理する ViewModel です。
/// </summary>
public sealed partial class DelayCountdownViewModel : ObservableObject
{
    [ObservableProperty]
    private int _remainingSeconds;

    [ObservableProperty]
    private int _totalSeconds;

    [ObservableProperty]
    private double _progress = 1.0;

    [ObservableProperty]
    private string _displaySecondsText = "3";

    [ObservableProperty]
    private string _statusText = "遅延キャプチャ待機中";

    [ObservableProperty]
    private string _hintText = "同じキーでキャンセル";

    /// <summary>
    /// カウントダウンの残り秒数および総秒数から表示プロパティを更新します。
    /// </summary>
    /// <param name="remainingSeconds">残り秒数。</param>
    /// <param name="totalSeconds">総秒数。</param>
    public void UpdateState(int remainingSeconds, int totalSeconds)
    {
        int safeTotal = Math.Max(1, totalSeconds);
        int safeRemaining = Math.Clamp(remainingSeconds, 0, safeTotal);

        TotalSeconds = safeTotal;
        RemainingSeconds = safeRemaining;
        Progress = (double)safeRemaining / safeTotal;
        DisplaySecondsText = safeRemaining.ToString();
    }
}
