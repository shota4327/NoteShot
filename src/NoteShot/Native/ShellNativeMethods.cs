using System.IO;
using System.Runtime.InteropServices;

namespace NoteShot.Native;

/// <summary>
/// Windows シェル API（ごみ箱移動等）の P/Invoke ラッパーを提供します。
/// </summary>
internal static class ShellNativeMethods
{
    private const uint FoDelete = 0x0003u;
    private const ushort FofSilent = 0x0004;
    private const ushort FofNoConfirmation = 0x0010;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofNoErrorUi = 0x0400;

    /// <summary>
    /// 指定されたファイルを Windows のごみ箱へ移動します。
    /// </summary>
    /// <param name="filePath">ごみ箱へ移動するファイルのパス。</param>
    /// <returns>移動に成功した場合は <see langword="true"/>。</returns>
    internal static bool TryMoveToRecycleBin(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return false;
        }

        string fullPath = Path.GetFullPath(filePath);
        // SHFileOperationW の pFrom は二重ヌル終端文字列を要求する
        string doubleNullTerminatedPath = $"{fullPath}\0\0";
        const ushort flags = FofAllowUndo | FofNoConfirmation | FofNoErrorUi | FofSilent;

        if (nint.Size == 8)
        {
            var op = new ShFileOpStruct64
            {
                Hwnd = nint.Zero,
                WFunc = FoDelete,
                PFrom = doubleNullTerminatedPath,
                PTo = null,
                FFlags = flags
            };

            int result = SHFileOperation64(ref op);
            return result == 0 && !op.FAnyOperationsAborted;
        }
        else
        {
            var op = new ShFileOpStruct32
            {
                Hwnd = nint.Zero,
                WFunc = FoDelete,
                PFrom = doubleNullTerminatedPath,
                PTo = null,
                FFlags = flags
            };

            int result = SHFileOperation32(ref op);
            return result == 0 && !op.FAnyOperationsAborted;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOpStruct64
    {
        public nint Hwnd;
        public uint WFunc;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string PFrom;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? PTo;
        public ushort FFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool FAnyOperationsAborted;
        public nint HNameMappings;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? LpszProgressTitle;
    }

    // 32bit Windows の SHFILEOPSTRUCTW は 1 バイトパッキングで定義されている
    [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Unicode)]
    private struct ShFileOpStruct32
    {
        public nint Hwnd;
        public uint WFunc;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string PFrom;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? PTo;
        public ushort FFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool FAnyOperationsAborted;
        public nint HNameMappings;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? LpszProgressTitle;
    }

    [DllImport("shell32.dll", EntryPoint = "SHFileOperationW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHFileOperation64(ref ShFileOpStruct64 lpFileOp);

    [DllImport("shell32.dll", EntryPoint = "SHFileOperationW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHFileOperation32(ref ShFileOpStruct32 lpFileOp);
}
