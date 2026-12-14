namespace NoteShot.Models;

/// <summary>
/// 画像データを保持せず、完了したスクリーンショット撮影の軽量メタデータのみを表すレコードです。
/// </summary>
/// <param name="Bounds">撮影対象の物理ピクセル矩形。</param>
/// <param name="Mode">実行されたキャプチャモード。</param>
/// <param name="WindowTitle">対象ウィンドウタイトルまたはコンテキスト名。</param>
/// <param name="CapturedAt">撮影日時（ローカルオフセット付き）。</param>
/// <param name="SavedFilePath">保存されたファイルパス（未保存の場合は <see langword="null"/>）。</param>
/// <param name="CopiedToClipboard">クリップボードへの画像コピーが成功したか。</param>
/// <param name="QrCode">画像から検出された QR コード情報（未検出または無効時は <see langword="null"/>）。</param>
/// <param name="QrCodeCopiedToClipboard">QR コード文字列のクリップボードへのコピーが成功したか。</param>
public sealed record CaptureSummary(
    PixelRect Bounds,
    CaptureMode Mode,
    string WindowTitle,
    DateTimeOffset CapturedAt,
    string? SavedFilePath = null,
    bool CopiedToClipboard = false,
    QrCodeResult? QrCode = null,
    bool QrCodeCopiedToClipboard = false)
{
    /// <summary>
    /// <see cref="CaptureResult"/> から画像データを除いた軽量メタデータを生成します。
    /// </summary>
    /// <param name="result">変換元のキャプチャ結果。</param>
    /// <returns>生成された <see cref="CaptureSummary"/>。</returns>
    public static CaptureSummary FromResult(CaptureResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return new CaptureSummary(
            result.Bounds,
            result.Mode,
            result.WindowTitle,
            result.CapturedAt,
            result.SavedFilePath,
            result.CopiedToClipboard,
            result.QrCode,
            result.QrCodeCopiedToClipboard);
    }
}
