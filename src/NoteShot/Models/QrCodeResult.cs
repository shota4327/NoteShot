namespace NoteShot.Models;

/// <summary>
/// スクリーンショット画像から解析・デコードされた QR コードの情報を表します。
/// </summary>
/// <param name="Text">デコードされた生の文字列。</param>
/// <param name="IsUrl">有効な HTTP/HTTPS URL として判定されたかどうか。</param>
/// <param name="Url">URL 判定が有効な場合に解析された <see cref="Uri"/>（非 URL の場合は <see langword="null"/>）。</param>
public sealed record QrCodeResult(
    string Text,
    bool IsUrl,
    Uri? Url = null);
