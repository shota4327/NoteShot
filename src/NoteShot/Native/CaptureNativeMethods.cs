using System.Runtime.InteropServices;

namespace NoteShot.Native;

/// <summary>
/// 画面キャプチャ・DWM 境界取得・マルチモニター DPI 取得用の Win32 P/Invoke 定義です。
/// </summary>
internal static class CaptureNativeMethods
{
    /// <summary>仮想デスクトップ左端の X 座標を取得するシステムメトリクス識別子。</summary>
    internal const int SmXVirtualScreen = 76;

    /// <summary>仮想デスクトップ上端の Y 座標を取得するシステムメトリクス識別子。</summary>
    internal const int SmYVirtualScreen = 77;

    /// <summary>仮想デスクトップ全体の幅を取得するシステムメトリクス識別子。</summary>
    internal const int SmCxVirtualScreen = 78;

    /// <summary>仮想デスクトップ全体の高さを取得するシステムメトリクス識別子。</summary>
    internal const int SmCyVirtualScreen = 79;

    /// <summary>BitBlt 転送元コピーフラグ（SRCCOPY）。</summary>
    internal const uint SrcCopy = 0x00CC0020u;

    /// <summary>BitBlt レイヤードウィンドウ含有フラグ（CAPTUREBLT）。</summary>
    internal const uint CaptureBlt = 0x40000000u;

    /// <summary>DWM ドロップシャドウ除外済みウィンドウ境界を取得する属性（DWMWA_EXTENDED_FRAME_BOUNDS）。</summary>
    internal const uint DwmwaExtendedFrameBounds = 9u;

    /// <summary>座標に最も近いモニターハンドルを返すフラグ（MONITOR_DEFAULTTONEAREST）。</summary>
    internal const uint MonitorDefaultToNearest = 2u;

    /// <summary>プライマリモニターを示すフラグ（MONITORINFOF_PRIMARY）。</summary>
    internal const uint MonitorInfoPrimary = 1u;

    /// <summary>実効 DPI を取得する種別（MDT_EFFECTIVE_DPI）。</summary>
    internal const int MdtEffectiveDpi = 0;

    /// <summary>
    /// モニター列挙コールバックのデリゲートです。
    /// </summary>
    /// <param name="hMonitor">モニターハンドル。</param>
    /// <param name="hdcMonitor">モニター DC ハンドル。</param>
    /// <param name="lprcMonitor">モニター矩形への参照。</param>
    /// <param name="dwData">ユーザー定義データ。</param>
    /// <returns>列挙を継続する場合は <see langword="true"/>。</returns>
    [return: MarshalAs(UnmanagedType.Bool)]
    internal delegate bool MonitorEnumProc(nint hMonitor, nint hdcMonitor, ref NativeRect lprcMonitor, nint dwData);

    /// <summary>
    /// Win32 RECT 構造体を表します。
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeRect
    {
        /// <summary>左端座標。</summary>
        public int Left;

        /// <summary>上端座標。</summary>
        public int Top;

        /// <summary>右端座標。</summary>
        public int Right;

        /// <summary>下端座標。</summary>
        public int Bottom;
    }

    /// <summary>
    /// Win32 POINT 構造体を表します。
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct NativePoint
    {
        /// <summary>X 座標。</summary>
        public int X;

        /// <summary>Y 座標。</summary>
        public int Y;
    }

    /// <summary>
    /// Win32 MONITORINFO 構造体を表します。
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeMonitorInfo
    {
        /// <summary>構造体のバイトサイズ。</summary>
        public int CbSize;

        /// <summary>モニター全体の物理境界。</summary>
        public NativeRect RcMonitor;

        /// <summary>タスクバー等を除いた作業領域。</summary>
        public NativeRect RcWork;

        /// <summary>モニター属性フラグ。</summary>
        public uint DwFlags;
    }

    /// <summary>
    /// 指定されたウィンドウまたは画面全体のデバイスコンテキストを取得します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    internal static extern nint GetDC(nint hWnd);

    /// <summary>
    /// 取得したデバイスコンテキストを解放します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern int ReleaseDC(nint hWnd, nint hDC);

    /// <summary>
    /// 指定されたシステムメトリクス値を取得します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern int GetSystemMetrics(int nIndex);

    /// <summary>
    /// 現在フォアグラウンドにあるウィンドウのハンドルを取得します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern nint GetForegroundWindow();

    /// <summary>
    /// 指定されたウィンドウが最小化（アイコン化）されているかを判定します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsIconic(nint hWnd);

    /// <summary>
    /// 指定されたウィンドウの外接矩形（物理ピクセル）を取得します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetWindowRect(nint hWnd, out NativeRect lpRect);

    /// <summary>
    /// 指定されたウィンドウのタイトル文字列長を取得します。
    /// </summary>
    [DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW", ExactSpelling = true, SetLastError = true)]
    internal static extern int GetWindowTextLengthW(nint hWnd);

    /// <summary>
    /// 指定されたウィンドウのタイトル文字列を取得します。
    /// </summary>
    [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    internal static extern int GetWindowTextW(nint hWnd, [Out] char[] lpString, int nMaxCount);

    /// <summary>
    /// 現在のマウスカーソル位置（物理スクリーン座標）を取得します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCursorPos(out NativePoint lpPoint);

    /// <summary>
    /// 指定されたスクリーン座標に対応するモニターハンドルを取得します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern nint MonitorFromPoint(NativePoint pt, uint dwFlags);

    /// <summary>
    /// 指定されたモニターの情報を取得します。
    /// </summary>
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetMonitorInfoW(nint hMonitor, ref NativeMonitorInfo lpmi);

    /// <summary>
    /// 接続されているディスプレイモニターを列挙します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumDisplayMonitors(
        nint hdc,
        nint lprcClip,
        MonitorEnumProc lpfnEnum,
        nint dwData);

    /// <summary>
    /// 指定されたデバイスコンテキストと互換性のあるメモリデバイスコンテキストを作成します。
    /// </summary>
    [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
    internal static extern SafeMemoryDcHandle CreateCompatibleDC(nint hDc);

    /// <summary>
    /// メモリデバイスコンテキストを削除します。
    /// </summary>
    [DllImport("gdi32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DeleteDC(nint hDc);

    /// <summary>
    /// 指定されたデバイスコンテキストと互換性のあるビットマップを作成します。
    /// </summary>
    [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
    internal static extern SafeGdiObjectHandle CreateCompatibleBitmap(nint hDc, int nWidth, int nHeight);

    /// <summary>
    /// 指定された GDI オブジェクトをデバイスコンテキストへ選択します。
    /// </summary>
    [DllImport("gdi32.dll", ExactSpelling = true)]
    internal static extern nint SelectObject(SafeMemoryDcHandle hDc, SafeGdiObjectHandle hObject);

    /// <summary>
    /// 退避していた旧 GDI オブジェクトをデバイスコンテキストへ復元します。
    /// </summary>
    [DllImport("gdi32.dll", ExactSpelling = true)]
    internal static extern nint SelectObject(SafeMemoryDcHandle hDc, nint hObject);

    /// <summary>
    /// 転送元デバイスコンテキストから転送先メモリ DC へ矩形領域のビットブロック転送を実行します。
    /// </summary>
    [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool BitBlt(
        SafeMemoryDcHandle hdcDest,
        int x,
        int y,
        int cx,
        int cy,
        SafeWindowDcHandle hdcSrc,
        int x1,
        int y1,
        uint rop);

    /// <summary>
    /// GDI オブジェクトを削除してリソースを解放します。
    /// </summary>
    [DllImport("gdi32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DeleteObject(nint hObject);

    /// <summary>
    /// DWM 管理下のウィンドウ属性（拡張フレーム境界など）を取得します。
    /// </summary>
    [DllImport("dwmapi.dll", ExactSpelling = true)]
    internal static extern int DwmGetWindowAttribute(
        nint hwnd,
        uint dwAttribute,
        out NativeRect pvAttribute,
        int cbAttribute);

    /// <summary>
    /// 指定されたモニターの実効 DPI を取得します。
    /// </summary>
    [DllImport("shcore.dll", ExactSpelling = true)]
    internal static extern int GetDpiForMonitor(
        nint hMonitor,
        int dpiType,
        out uint dpiX,
        out uint dpiY);
}
