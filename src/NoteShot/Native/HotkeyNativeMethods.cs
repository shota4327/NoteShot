using System.Runtime.InteropServices;

namespace NoteShot.Native;

/// <summary>
/// グローバルホットキー登録および低レベルキーボードフック用の Win32 P/Invoke 定義です。
/// </summary>
internal static class HotkeyNativeMethods
{
    /// <summary>低レベルキーボードフック種別（WH_KEYBOARD_LL）。</summary>
    internal const int WhKeyboardLl = 13;

    /// <summary>RegisterHotKey 通知メッセージ（WM_HOTKEY）。</summary>
    internal const int WmHotkey = 0x0312;

    /// <summary>キー押下メッセージ（WM_KEYDOWN）。</summary>
    internal const int WmKeyDown = 0x0100;

    /// <summary>キー解放メッセージ（WM_KEYUP）。</summary>
    internal const int WmKeyUp = 0x0101;

    /// <summary>システムキー押下メッセージ（WM_SYSKEYDOWN、Alt 併用時など）。</summary>
    internal const int WmSysKeyDown = 0x0104;

    /// <summary>システムキー解放メッセージ（WM_SYSKEYUP）。</summary>
    internal const int WmSysKeyUp = 0x0105;

    /// <summary>キー押し続けによる連続発火を抑止する修飾フラグ（MOD_NOREPEAT）。</summary>
    internal const uint ModNoRepeat = 0x4000u;

    /// <summary>KBDLLHOOKSTRUCT.Flags の Alt キー押下フラグ（LLKHF_ALTDOWN）。</summary>
    internal const uint LlkhfAltDown = 0x00000020u;

    /// <summary>メッセージループ終了メッセージ（WM_QUIT）。</summary>
    internal const uint WmQuit = 0x0012u;

    /// <summary>キューからメッセージを削除せずに確認する PeekMessage フラグ（PM_NOREMOVE）。</summary>
    internal const uint PmNoRemove = 0x0000u;

    /// <summary>メッセージ専用ウィンドウの親ハンドル（HWND_MESSAGE）。</summary>
    internal static readonly nint HwndMessage = new(-3);

    /// <summary>
    /// 低レベルキーボードフックのコールバックデリゲートです。
    /// </summary>
    /// <param name="nCode">フックコード。</param>
    /// <param name="wParam">ウィンドウメッセージ識別子。</param>
    /// <param name="lParam"><see cref="KbdLlHookStruct"/> へのポインタ。</param>
    /// <returns>次のフックの戻り値、またはイベント消費時は非 0。</returns>
    internal delegate nint LowLevelKeyboardProc(int nCode, nint wParam, nint lParam);

    /// <summary>
    /// 低レベルキーボードイベント情報（KBDLLHOOKSTRUCT）を表します。
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct KbdLlHookStruct
    {
        /// <summary>仮想キーコード。</summary>
        public uint VkCode;

        /// <summary>ハードウェアスキャンコード。</summary>
        public uint ScanCode;

        /// <summary>拡張キー・注入・Alt 状態等のフラグ。</summary>
        public uint Flags;

        /// <summary>メッセージのタイムスタンプ。</summary>
        public uint Time;

        /// <summary>追加情報。</summary>
        public nuint DwExtraInfo;
    }

    /// <summary>
    /// Win32 メッセージ構造体（MSG）を表します。
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeMsg
    {
        /// <summary>対象ウィンドウハンドル。</summary>
        public nint Hwnd;

        /// <summary>ウィンドウメッセージ識別子。</summary>
        public uint Message;

        /// <summary>メッセージ付加情報 WPARAM。</summary>
        public nint WParam;

        /// <summary>メッセージ付加情報 LPARAM。</summary>
        public nint LParam;

        /// <summary>メッセージ発生時刻。</summary>
        public uint Time;

        /// <summary>メッセージ発生時のカーソル X 座標。</summary>
        public int PtX;

        /// <summary>メッセージ発生時のカーソル Y 座標。</summary>
        public int PtY;
    }

    /// <summary>
    /// システム全体のホットキーを登録します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    /// <summary>
    /// 登録済みのグローバルホットキーを解除します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnregisterHotKey(nint hWnd, int id);

    /// <summary>
    /// 低レベルキーボードフックをインストールします。
    /// </summary>
    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", ExactSpelling = true, SetLastError = true)]
    internal static extern SafeHookHandle SetWindowsHookEx(
        int idHook,
        LowLevelKeyboardProc lpfn,
        nint hMod,
        uint dwThreadId);

    /// <summary>
    /// フックプロシージャをフックチェーンから削除します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnhookWindowsHookEx(nint hhk);

    /// <summary>
    /// フック情報を次のフックプロシージャへ渡します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

    /// <summary>
    /// 指定された仮想キーの現在の押下状態を取得します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern short GetAsyncKeyState(int vKey);

    /// <summary>
    /// 指定されたモジュールのハンドルを取得します。
    /// </summary>
    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    internal static extern nint GetModuleHandle(string? lpModuleName);

    /// <summary>
    /// 現在の呼び出し元スレッドの Win32 ネイティブスレッド ID を取得します。
    /// </summary>
    [DllImport("kernel32.dll", ExactSpelling = true)]
    internal static extern uint GetCurrentThreadId();

    /// <summary>
    /// 呼び出し元スレッドのメッセージキューからメッセージを取得します。
    /// </summary>
    [DllImport("user32.dll", EntryPoint = "GetMessageW", ExactSpelling = true)]
    internal static extern int GetMessageW(out NativeMsg lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    /// <summary>
    /// メッセージキュー内のメッセージを確認します（キュー初期化にも使用）。
    /// </summary>
    [DllImport("user32.dll", EntryPoint = "PeekMessageW", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool PeekMessageW(
        out NativeMsg lpMsg,
        nint hWnd,
        uint wMsgFilterMin,
        uint wMsgFilterMax,
        uint wRemoveMsg);

    /// <summary>
    /// 仮想キーメッセージを文字メッセージへ変換します。
    /// </summary>
    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool TranslateMessage(ref NativeMsg lpMsg);

    /// <summary>
    /// メッセージをウィンドウプロシージャへディスパッチします。
    /// </summary>
    [DllImport("user32.dll", EntryPoint = "DispatchMessageW", ExactSpelling = true)]
    internal static extern nint DispatchMessageW(ref NativeMsg lpMsg);

    /// <summary>
    /// 指定されたスレッドのメッセージキューへメッセージをポストします。
    /// </summary>
    [DllImport("user32.dll", EntryPoint = "PostThreadMessageW", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool PostThreadMessageW(uint idThread, uint msg, nint wParam, nint lParam);
}
