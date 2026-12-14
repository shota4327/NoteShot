using System.Collections.Frozen;
using NoteShot.Models;
using NoteShot.Native;

namespace NoteShot.Services;

/// <summary>
/// 低レベルキーボードフックのキーイベント判定結果を表します。
/// </summary>
/// <param name="ShouldSwallow">OS や他アプリへキーイベントを伝播させず消費する場合は <see langword="true"/>。</param>
/// <param name="TriggeredMode">新規にホットキーが発火した場合のキャプチャモード。</param>
/// <param name="TriggeredGesture">新規にホットキーが発火した場合のジェスチャー。</param>
public readonly record struct HotkeyHookMatchResult(
    bool ShouldSwallow,
    CaptureMode? TriggeredMode,
    HotkeyGesture? TriggeredGesture)
{
    /// <summary>
    /// フック対象外として OS へイベントを通過させる結果。
    /// </summary>
    public static HotkeyHookMatchResult NotHandled => new(false, null, null);
}

/// <summary>
/// 低レベルキーボードフック（<c>WH_KEYBOARD_LL</c>）における一致判定と
/// オートリピート抑止・キーアップ消費を管理する純粋ロジッククラスです。
/// </summary>
public sealed class HotkeyHookMatcher
{
    private readonly object _syncLock = new();
    private readonly Dictionary<HotkeyGesture, CaptureMode> _bindings = [];
    private readonly HashSet<int> _swallowedVirtualKeys = [];
    private volatile FrozenSet<int> _monitoredVirtualKeys = FrozenSet<int>.Empty;

    /// <summary>
    /// 現在フック対象として保持されているホットキーバインド件数を取得します。
    /// </summary>
    public int BindingCount
    {
        get
        {
            lock (_syncLock)
            {
                return _bindings.Count;
            }
        }
    }

    /// <summary>
    /// 指定された仮想キーコードが現在のフック監視対象に含まれるかをロックフリーで高速判定します。
    /// </summary>
    /// <param name="virtualKey">判定対象の仮想キーコード。</param>
    /// <returns>監視対象に登録されている仮想キーであれば <see langword="true"/>。</returns>
    public bool IsMonitoredVirtualKey(int virtualKey)
    {
        return _monitoredVirtualKeys.Contains(virtualKey);
    }

    /// <summary>
    /// フック対象とするホットキーバインドを更新します。
    /// </summary>
    /// <param name="bindings">モードごとのジェスチャーマップ。</param>
    public void SetBindings(IReadOnlyDictionary<CaptureMode, HotkeyGesture> bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);

        lock (_syncLock)
        {
            _bindings.Clear();
            _swallowedVirtualKeys.Clear();

            var monitoredKeys = new HashSet<int>();
            foreach ((CaptureMode mode, HotkeyGesture gesture) in bindings)
            {
                _bindings[gesture] = mode;
                monitoredKeys.Add(gesture.VirtualKey);
            }

            _monitoredVirtualKeys = monitoredKeys.Count == 0
                ? FrozenSet<int>.Empty
                : monitoredKeys.ToFrozenSet();
        }
    }

    /// <summary>
    /// 登録済みバインドおよび押下ガード状態をすべてクリアします。
    /// </summary>
    public void Clear()
    {
        lock (_syncLock)
        {
            _bindings.Clear();
            _swallowedVirtualKeys.Clear();
            _monitoredVirtualKeys = FrozenSet<int>.Empty;
        }
    }

    /// <summary>
    /// キーイベントを評価し、消費可否およびトリガー対象を返します。
    /// </summary>
    /// <param name="message">ウィンドウメッセージ（<c>WM_KEYDOWN</c> 等）。</param>
    /// <param name="virtualKey">イベント対象の仮想キーコード。</param>
    /// <param name="activeModifiers">イベント時点で押下されている修飾キー。</param>
    /// <returns>判定結果。</returns>
    public HotkeyHookMatchResult ProcessKeyEvent(int message, int virtualKey, HotkeyModifiers activeModifiers)
    {
        lock (_syncLock)
        {
            if (IsKeyDownMessage(message))
            {
                return HandleKeyDown(virtualKey, activeModifiers);
            }

            if (IsKeyUpMessage(message))
            {
                return HandleKeyUp(virtualKey);
            }

            return HotkeyHookMatchResult.NotHandled;
        }
    }

    private HotkeyHookMatchResult HandleKeyDown(int virtualKey, HotkeyModifiers activeModifiers)
    {
        // 押下中のリピートイベントは再発火させず、OS 側へも渡さず消費する
        if (_swallowedVirtualKeys.Contains(virtualKey))
        {
            return new HotkeyHookMatchResult(true, null, null);
        }

        var candidate = new HotkeyGesture(activeModifiers, virtualKey);
        if (_bindings.TryGetValue(candidate, out CaptureMode mode))
        {
            _swallowedVirtualKeys.Add(virtualKey);
            return new HotkeyHookMatchResult(true, mode, candidate);
        }

        return HotkeyHookMatchResult.NotHandled;
    }

    private HotkeyHookMatchResult HandleKeyUp(int virtualKey)
    {
        // 修飾キーは _swallowedVirtualKeys に入らないため常に通過し、キー固着を防止する
        if (_swallowedVirtualKeys.Remove(virtualKey))
        {
            return new HotkeyHookMatchResult(true, null, null);
        }

        return HotkeyHookMatchResult.NotHandled;
    }

    private static bool IsKeyDownMessage(int message)
    {
        return message is HotkeyNativeMethods.WmKeyDown or HotkeyNativeMethods.WmSysKeyDown;
    }

    private static bool IsKeyUpMessage(int message)
    {
        return message is HotkeyNativeMethods.WmKeyUp or HotkeyNativeMethods.WmSysKeyUp;
    }
}
