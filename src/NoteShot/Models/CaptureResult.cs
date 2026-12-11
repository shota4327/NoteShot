using System.Windows.Media.Imaging;

namespace NoteShot.Models;

/// <summary>
/// スクリーンショット撮影および後続処理（自動保存・クリップボードコピー）の結果を表します。
/// </summary>
/// <param name="Image">撮影されたフリーズ済み画像。</param>
/// <param name="Bounds">撮影対象の物理ピクセル矩形。</param>
/// <param name="Mode">実行されたキャプチャモード。</param>
/// <param name="WindowTitle">対象ウィンドウタイトルまたはコンテキスト名。</param>
/// <param name="CapturedAt">撮影日時（ローカルオフセット付き）。</param>
/// <param name="SavedFilePath">保存されたファイルパス（未保存の場合は <see langword="null"/>）。</param>
/// <param name="CopiedToClipboard">クリップボードへの画像コピーが成功したか。</param>
public sealed record CaptureResult(
    BitmapSource Image,
    PixelRect Bounds,
    CaptureMode Mode,
    string WindowTitle,
    DateTimeOffset CapturedAt,
    string? SavedFilePath = null,
    bool CopiedToClipboard = false);
