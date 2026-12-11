using System.ComponentModel;
using System.Windows;

namespace NoteShot;

/// <summary>
/// NoteShot の初期メインウィンドウ。
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>
    /// トレイからの終了指示などによりウィンドウの実際のクローズを許可するかを取得または設定します。
    /// </summary>
    public bool AllowClose { get; set; }

    /// <summary>
    /// <see cref="MainWindow"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    public MainWindow()
    {
        InitializeComponent();
    }

    /// <summary>
    /// ウィンドウを表示状態にし、最小化を解除して最前面へアクティブ化します。
    /// </summary>
    public void ShowAndActivate()
    {
        if (!IsVisible)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();

        // タスクトレイや別プロセスからの復帰時に確実に前面へ表示する
        bool wasTopmost = Topmost;
        Topmost = true;
        Topmost = wasTopmost;
        Focus();
    }

    /// <inheritdoc />
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!AllowClose)
        {
            // 通常の閉じるボタン操作では終了せずタスクトレイへ格納する
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnClosing(e);
    }
}
