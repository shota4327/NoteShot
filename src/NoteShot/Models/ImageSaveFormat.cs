namespace NoteShot.Models;

/// <summary>
/// スクリーンショットの保存画像形式を表します。
/// </summary>
public enum ImageSaveFormat
{
    /// <summary>
    /// PNG 形式（可逆圧縮）で保存します。
    /// </summary>
    Png,

    /// <summary>
    /// JPEG 形式（非可逆圧縮）で保存します。
    /// </summary>
    Jpeg
}
