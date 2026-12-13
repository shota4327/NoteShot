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

    /// <summary>DWM クローク状態を取得する属性（DWMWA_CLOAKED）。</summary>
    internal const uint DwmwaCloaked = 14u;

    /// <summary>拡張ウィンドウスタイルを取得するインデックス（GWL_EXSTYLE）。</summary>
    internal const int GwlExStyle = -20;

    /// <summary>クリック透過拡張ウィンドウスタイル（WS_EX_TRANSPARENT）。</summary>
    internal const int WsExTransparent = 0x00000020;

    /// <summary>レイヤードウィンドウ拡張スタイル（WS_EX_LAYERED）。</summary>
    internal const int WsExLayered = 0x00080000;

    /// <summary>ツールウィンドウ拡張スタイル（WS_EX_TOOLWINDOW）。</summary>
    internal const int WsExToolWindow = 0x00000080;

    /// <summary>アクティブ化抑止拡張ウィンドウスタイル（WS_EX_NOACTIVATE）。</summary>
    internal const int WsExNoActivate = 0x08000000;

    /// <summary>標準カーソル幅を取得するシステムメトリクス識別子（SM_CXCURSOR）。</summary>
    internal const int SmCxCursor = 13;

    /// <summary>標準カーソル高さを取得するシステムメトリクス識別子（SM_CYCURSOR）。</summary>
    internal const int SmCyCursor = 14;

    /// <summary>カーソルが表示状態であることを示すフラグ（CURSOR_SHOWING）。</summary>
    internal const uint CursorShowing = 0x00000001u;

    /// <summary>アイコンおよびマスクを通常描画するフラグ（DI_NORMAL）。</summary>
    internal const uint DiNormal = 0x0003u;

    /// <summary>最前面ウィンドウ（HWND_TOPMOST）を表す疑似ハンドル。</summary>
    internal static readonly nint HwndTopMost = new(-1);

    /// <summary>サイズを変更しない SetWindowPos フラグ（SWP_NOSIZE）。</summary>
    internal const uint SwpNoSize = 0x0001u;

    /// <summary>位置を変更しない SetWindowPos フラグ（SWP_NOMOVE）。</summary>
    internal const uint SwpNoMove = 0x0002u;

    /// <summary>Z オーダーを変更しない SetWindowPos フラグ（SWP_NOZORDER）。</summary>
    internal const uint SwpNoZOrder = 0x0004u;

    /// <summary>ウィンドウをアクティブ化しない SetWindowPos フラグ（SWP_NOACTIVATE）。</summary>
    internal const uint SwpNoActivate = 0x0010u;

    /// <summary>ウィンドウを表示する SetWindowPos フラグ（SWP_SHOWWINDOW）。</summary>
    internal const uint SwpShowWindow = 0x0040u;

    /// <summary>
    /// ウィンドウ列挙コールバックのデリゲートです。
    /// </summary>
    /// <param name="hWnd">対象ウィンドウハンドル。</param>
    /// <param name="lParam">ユーザー定義データ。</param>
    /// <returns>列挙を継続する場合は <see langword="true"/>。</returns>
    [return: MarshalAs(UnmanagedType.Bool)]
    internal delegate bool EnumWindowsProc(nint hWnd, nint lParam);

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
    /// Win32 CURSORINFO 構造体を表します。
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeCursorInfo
    {
        /// <summary>構造体のバイトサイズ。</summary>
        public int CbSize;

        /// <summary>カーソル状態フラグ。</summary>
        public uint Flags;

        /// <summary>カーソルハンドル。</summary>
        public nint HCursor;

        /// <summary>カーソル位置の物理スクリーン座標。</summary>
        public NativePoint PtScreenPos;
    }

    /// <summary>
    /// Win32 ICONINFO 構造体を表します。
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeIconInfo
    {
        /// <summary>アイコンであるか（カーソルの場合は <see langword="false"/>）。</summary>
        [MarshalAs(UnmanagedType.Bool)]
        public bool FIcon;

        /// <summary>ホットスポットの X 座標。</summary>
        public int XHotspot;

        /// <summary>ホットスポットの Y 座標。</summary>
        public int YHotspot;

        /// <summary>モノクロマスクビットマップハンドル。</summary>
        public nint HbmMask;

        /// <summary>カラービットマップハンドル。</summary>
        public nint HbmColor;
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
    /// 指定されたウィンドウのクライアント領域（タイトルバー・枠線を除く）矩形を取得します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetClientRect(nint hWnd, out NativeRect lpRect);

    /// <summary>
    /// 指定されたウィンドウのクライアント座標を物理スクリーン座標へ変換します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ClientToScreen(nint hWnd, ref NativePoint lpPoint);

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
    /// マウスカーソル位置を物理スクリーン座標へ移動します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetCursorPos(int x, int y);

    /// <summary>
    /// 現在のグローバルカーソル情報（表示状態・ハンドル・スクリーン座標）を取得します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCursorInfo(ref NativeCursorInfo pci);

    /// <summary>
    /// 指定されたアイコンまたはカーソルハンドルを複製します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    internal static extern SafeIconHandle CopyIcon(nint hIcon);

    /// <summary>
    /// 複製されたアイコンまたはカーソルハンドルを破棄します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DestroyIcon(nint hIcon);

    /// <summary>
    /// アイコンまたはカーソルのホットスポットとビットマップ情報を取得します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetIconInfo(SafeIconHandle hIcon, out NativeIconInfo piconinfo);

    /// <summary>
    /// 指定されたデバイスコンテキストへアイコンまたはカーソルを描画します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DrawIconEx(
        SafeMemoryDcHandle hdc,
        int xLeft,
        int yTop,
        SafeIconHandle hIcon,
        int cxWidth,
        int cyWidth,
        uint istepIfAniCur,
        nint hbrFlickerFreeDraw,
        uint diFlags);

    /// <summary>
    /// トップレベルウィンドウを Z オーダー順に列挙します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);

    /// <summary>
    /// 指定された親ウィンドウ配下の子ウィンドウを列挙します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumChildWindows(nint hWndParent, EnumWindowsProc lpEnumFunc, nint lParam);

    /// <summary>
    /// 指定されたウィンドウが可視状態であるかを判定します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindowVisible(nint hWnd);

    /// <summary>
    /// 指定されたウィンドウのスタイルまたは拡張スタイルを取得します。
    /// </summary>
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", ExactSpelling = true, SetLastError = true)]
    internal static extern int GetWindowLongW(nint hWnd, int nIndex);

    /// <summary>
    /// 指定されたウィンドウのスタイルまたは拡張スタイルを設定します。
    /// </summary>
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", ExactSpelling = true, SetLastError = true)]
    internal static extern int SetWindowLongW(nint hWnd, int nIndex, int dwNewLong);

    /// <summary>
    /// 指定されたウィンドウのクラス名を取得します。
    /// </summary>
    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    internal static extern int GetClassNameW(nint hWnd, [Out] char[] lpClassName, int nMaxCount);

    /// <summary>
    /// ウィンドウの物理位置・サイズ・Z オーダーを変更します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowPos(
        nint hWnd,
        nint hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);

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
    /// DWM 管理下のウィンドウ属性（整数値フラグなど）を取得します。
    /// </summary>
    [DllImport("dwmapi.dll", ExactSpelling = true)]
    internal static extern int DwmGetWindowAttribute(
        nint hwnd,
        uint dwAttribute,
        out int pvAttribute,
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
