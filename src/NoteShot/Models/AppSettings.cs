namespace NoteShot.Models;

/// <summary>
/// NoteShot のポータブル設定（settings.json）を表す設定モデルです。
/// </summary>
public sealed class AppSettings
{
    /// <summary>
    /// 既定の保存先フォルダ名（実行ファイルと同階層基準）。
    /// </summary>
    public const string DefaultSaveDirectory = "Captures";

    /// <summary>
    /// 既定の保存ファイル名テンプレート。
    /// </summary>
    public const string DefaultFileNameTemplate = "{Date}_{Time}_{Title}";

    /// <summary>
    /// 既定の JPEG 保存品質。
    /// </summary>
    public const int DefaultJpegQuality = 90;

    /// <summary>
    /// JPEG 保存品質の最小値。
    /// </summary>
    public const int MinJpegQuality = 1;

    /// <summary>
    /// JPEG 保存品質の最大値。
    /// </summary>
    public const int MaxJpegQuality = 100;

    /// <summary>
    /// 既定の遅延キャプチャ待機秒数。
    /// </summary>
    public const int DefaultDelaySeconds = 3;

    /// <summary>
    /// 遅延キャプチャで許可される待機秒数（3秒・5秒・10秒の 3 択）を取得します。
    /// </summary>
    public static readonly IReadOnlyList<int> AllowedDelaySeconds = [3, 5, 10];

    /// <summary>
    /// キャプチャ画像の保存先フォルダパス（相対または絶対パス）を取得または設定します。
    /// </summary>
    public string SaveDirectory { get; set; } = DefaultSaveDirectory;

    /// <summary>
    /// キャプチャ画像の保存形式を取得または設定します。
    /// </summary>
    public ImageSaveFormat ImageFormat { get; set; } = ImageSaveFormat.Png;

    /// <summary>
    /// JPEG 保存時の画質（1〜100）を取得または設定します。
    /// </summary>
    public int JpegQuality { get; set; } = DefaultJpegQuality;

    /// <summary>
    /// 保存ファイル名の命名テンプレートを取得または設定します。
    /// </summary>
    public string FileNameTemplate { get; set; } = DefaultFileNameTemplate;

    /// <summary>
    /// 全画面キャプチャの対象モニター範囲を取得または設定します。
    /// </summary>
    public FullScreenCaptureTarget FullScreenTarget { get; set; } = FullScreenCaptureTarget.AllMonitors;

    /// <summary>
    /// 撮影画像内の QR コードを自動読み取り・クリップボードコピーするかを取得または設定します。
    /// </summary>
    public bool EnableQrAutoRead { get; set; } = true;

    /// <summary>
    /// 撮影画像をクリップボードへ自動コピーするかを取得または設定します。
    /// </summary>
    public bool CopyImageToClipboard { get; set; } = true;

    /// <summary>
    /// 撮影画像にマウスカーソルを含めるかを取得または設定します。
    /// </summary>
    public bool IncludeMouseCursor { get; set; }

    /// <summary>
    /// 撮影完了時にトースト通知を表示するかを取得または設定します。
    /// </summary>
    public bool ShowCompletionNotification { get; set; } = true;

    /// <summary>
    /// 撮影完了時にシャッター音を再生するかを取得または設定します。
    /// </summary>
    public bool PlayShutterSound { get; set; }

    /// <summary>
    /// 遅延キャプチャ時のカウントダウン秒数（3 / 5 / 10 秒）を取得または設定します。
    /// </summary>
    public int DelaySeconds { get; set; } = DefaultDelaySeconds;

    /// <summary>
    /// 起動時にウィンドウを開かずタスクトレイへ格納して常駐するかを取得または設定します。
    /// </summary>
    public bool StartMinimizedToTray { get; set; }

    /// <summary>
    /// Windows ログオン時の自動起動を有効にするかを取得または設定します。
    /// </summary>
    public bool RunAtStartup { get; set; }

    /// <summary>
    /// 履歴の最大保存件数（null の場合は無制限）を取得または設定します。
    /// </summary>
    public int? MaxHistoryCount { get; set; }

    /// <summary>
    /// 履歴の最大保存日数（null の場合は無制限）を取得または設定します。
    /// </summary>
    public int? MaxHistoryDays { get; set; }

    /// <summary>
    /// 履歴削除時にごみ箱へ移動するかを取得または設定します。
    /// </summary>
    public bool DeleteToRecycleBin { get; set; } = true;

    /// <summary>
    /// 操作がない場合にワークスペースウィンドウを自動でフェードアウトして閉じるかを取得または設定します。
    /// </summary>
    public bool EnableWorkspaceAutoHide { get; set; } = true;

    /// <summary>
    /// ホットキー設定を取得または設定します。
    /// </summary>
    public HotkeySettings Hotkeys { get; set; } = HotkeySettings.CreateDefault();

    /// <summary>
    /// 記憶されたワークスペースウィンドウの位置・サイズ（未記憶時は <see langword="null"/>）を取得または設定します。
    /// </summary>
    public WorkspaceWindowBounds? WorkspaceWindowBounds { get; set; }

    /// <summary>
    /// 既定値で初期化された <see cref="AppSettings"/> を生成します。
    /// </summary>
    /// <returns>既定設定インスタンス。</returns>
    public static AppSettings CreateDefault() => new();

    /// <summary>
    /// 現在の設定値のディープコピーを生成します。
    /// </summary>
    /// <returns>同じ設定値を保持する新しい <see cref="AppSettings"/> インスタンス。</returns>
    public AppSettings Clone()
    {
        return new AppSettings
        {
            SaveDirectory = SaveDirectory,
            ImageFormat = ImageFormat,
            JpegQuality = JpegQuality,
            FileNameTemplate = FileNameTemplate,
            FullScreenTarget = FullScreenTarget,
            EnableQrAutoRead = EnableQrAutoRead,
            CopyImageToClipboard = CopyImageToClipboard,
            IncludeMouseCursor = IncludeMouseCursor,
            ShowCompletionNotification = ShowCompletionNotification,
            PlayShutterSound = PlayShutterSound,
            DelaySeconds = DelaySeconds,
            StartMinimizedToTray = StartMinimizedToTray,
            RunAtStartup = RunAtStartup,
            MaxHistoryCount = MaxHistoryCount,
            MaxHistoryDays = MaxHistoryDays,
            DeleteToRecycleBin = DeleteToRecycleBin,
            EnableWorkspaceAutoHide = EnableWorkspaceAutoHide,
            Hotkeys = (Hotkeys ?? HotkeySettings.CreateDefault()).Clone(),
            WorkspaceWindowBounds = WorkspaceWindowBounds is null ? null : WorkspaceWindowBounds with { }
        };
    }

    /// <summary>
    /// 遅延キャプチャ秒数を許可値（3 / 5 / 10 秒）へ正規化します。許可外の値は既定値（3 秒）へフォールバックします。
    /// </summary>
    /// <param name="value">入力された遅延秒数。</param>
    /// <returns>正規化された遅延秒数（3、5、または 10）。</returns>
    public static int NormalizeDelaySeconds(int value)
    {
        return value is 3 or 5 or 10 ? value : DefaultDelaySeconds;
    }

    /// <summary>
    /// 範囲外の数値や不正な文字列値を安全な有効範囲・既定値へ正規化します。
    /// </summary>
    public void Normalize()
    {
        SaveDirectory = string.IsNullOrWhiteSpace(SaveDirectory)
            ? DefaultSaveDirectory
            : SaveDirectory.Trim();

        if (!Enum.IsDefined(ImageFormat))
        {
            ImageFormat = ImageSaveFormat.Png;
        }

        JpegQuality = Math.Clamp(JpegQuality, MinJpegQuality, MaxJpegQuality);

        FileNameTemplate = string.IsNullOrWhiteSpace(FileNameTemplate)
            ? DefaultFileNameTemplate
            : FileNameTemplate.Trim();

        if (!Enum.IsDefined(FullScreenTarget))
        {
            FullScreenTarget = FullScreenCaptureTarget.AllMonitors;
        }

        DelaySeconds = NormalizeDelaySeconds(DelaySeconds);
        MaxHistoryCount = MaxHistoryCount is > 0 ? MaxHistoryCount : null;
        MaxHistoryDays = MaxHistoryDays is > 0 ? MaxHistoryDays : null;

        Hotkeys ??= HotkeySettings.CreateDefault();
        Hotkeys.Normalize();

        if (WorkspaceWindowBounds is not null && !WorkspaceWindowBounds.IsValid())
        {
            WorkspaceWindowBounds = null;
        }
    }
}
