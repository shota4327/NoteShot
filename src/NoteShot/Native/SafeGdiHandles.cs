using Microsoft.Win32.SafeHandles;

namespace NoteShot.Native;

/// <summary>
/// ウィンドウまたはデスクトップのデバイスコンテキスト（HDC）を <see cref="CaptureNativeMethods.ReleaseDC"/> で安全に解放するラッパーです。
/// </summary>
internal sealed class SafeWindowDcHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    private readonly nint _hWnd;

    /// <summary>
    /// 指定されたウィンドウハンドルおよびデバイスコンテキストで <see cref="SafeWindowDcHandle"/> を初期化します。
    /// </summary>
    /// <param name="hWnd">デバイスコンテキストの取得元ウィンドウハンドル（画面全体の場合は <see cref="nint.Zero"/>）。</param>
    /// <param name="hDc">取得されたデバイスコンテキストハンドル。</param>
    internal SafeWindowDcHandle(nint hWnd, nint hDc)
        : base(ownsHandle: true)
    {
        _hWnd = hWnd;
        SetHandle(hDc);
    }

    /// <summary>
    /// 指定されたウィンドウ（または <see cref="nint.Zero"/> で画面全体）のデバイスコンテキストを取得します。
    /// </summary>
    /// <param name="hWnd">対象ウィンドウハンドル。</param>
    /// <returns>取得した <see cref="SafeWindowDcHandle"/>。</returns>
    internal static SafeWindowDcHandle FromWindow(nint hWnd)
    {
        nint hDc = CaptureNativeMethods.GetDC(hWnd);
        return new SafeWindowDcHandle(hWnd, hDc);
    }

    /// <summary>
    /// 保持しているデバイスコンテキストを <see cref="CaptureNativeMethods.ReleaseDC"/> で解放します。
    /// </summary>
    /// <returns>解放に成功した場合は <see langword="true"/>。</returns>
    protected override bool ReleaseHandle()
    {
        return CaptureNativeMethods.ReleaseDC(_hWnd, handle) != 0;
    }
}

/// <summary>
/// <see cref="CaptureNativeMethods.CreateCompatibleDC"/> で作成したメモリ DC を <see cref="CaptureNativeMethods.DeleteDC"/> で安全に解放するラッパーです。
/// </summary>
internal sealed class SafeMemoryDcHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    /// <summary>
    /// <see cref="SafeMemoryDcHandle"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    public SafeMemoryDcHandle()
        : base(ownsHandle: true)
    {
    }

    /// <summary>
    /// 保持しているメモリデバイスコンテキストを <see cref="CaptureNativeMethods.DeleteDC"/> で破棄します。
    /// </summary>
    /// <returns>破棄に成功した場合は <see langword="true"/>。</returns>
    protected override bool ReleaseHandle()
    {
        return CaptureNativeMethods.DeleteDC(handle);
    }
}

/// <summary>
/// GDI オブジェクト（HBITMAP 等）を <see cref="CaptureNativeMethods.DeleteObject"/> で安全に解放するラッパーです。
/// </summary>
internal sealed class SafeGdiObjectHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    /// <summary>
    /// <see cref="SafeGdiObjectHandle"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    public SafeGdiObjectHandle()
        : base(ownsHandle: true)
    {
    }

    /// <summary>
    /// 既存の GDI オブジェクトハンドルを引き受けて <see cref="SafeGdiObjectHandle"/> を初期化します。
    /// </summary>
    /// <param name="existingHandle">解放対象となる GDI オブジェクトハンドル。</param>
    internal SafeGdiObjectHandle(nint existingHandle)
        : base(ownsHandle: true)
    {
        SetHandle(existingHandle);
    }

    /// <summary>
    /// 保持している GDI オブジェクトを <see cref="CaptureNativeMethods.DeleteObject"/> で破棄します。
    /// </summary>
    /// <returns>破棄に成功した場合は <see langword="true"/>。</returns>
    protected override bool ReleaseHandle()
    {
        return CaptureNativeMethods.DeleteObject(handle);
    }
}

/// <summary>
/// 複製されたアイコンまたはカーソルハンドル（HICON/HCURSOR）を <see cref="CaptureNativeMethods.DestroyIcon"/> で安全に解放するラッパーです。
/// </summary>
internal sealed class SafeIconHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    /// <summary>
    /// <see cref="SafeIconHandle"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    public SafeIconHandle()
        : base(ownsHandle: true)
    {
    }

    /// <summary>
    /// 保持しているアイコンまたはカーソルハンドルを <see cref="CaptureNativeMethods.DestroyIcon"/> で破棄します。
    /// </summary>
    /// <returns>破棄に成功した場合は <see langword="true"/>。</returns>
    protected override bool ReleaseHandle()
    {
        return CaptureNativeMethods.DestroyIcon(handle);
    }
}
