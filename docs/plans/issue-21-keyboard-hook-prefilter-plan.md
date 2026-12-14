# Issue #21 実装計画: 低レベルキーボードフックの対象キー事前フィルタリングによる入力負荷軽減

## 1. 目的とスコープ
GitHub Issue #21（`[性能改善] 低レベルキーボードフックの対象キー事前フィルタリングによる入力負荷軽減`）に対応し、低レベルキーボードフック（`WH_KEYBOARD_LL`）における不要な P/Invoke 呼び出しを排除してシステム全体の入力遅延リスクを最小化する。

- `WH_KEYBOARD_LL` コールバック（`LowLevelKeyboardHook.HookCallback`）は OS 全体のすべてのキー入力に対して呼び出される。
- 現状は監視対象外の通常キー入力時にも毎回 `GetCurrentModifiers` を呼び出し、最大 11 回の `GetAsyncKeyState` P/Invoke を実行している。
- 監視対象の仮想キーコード（`vkCode`）かどうかを先にロックフリーかつ O(1) で判定し、対象外キーは `GetCurrentModifiers` を一切呼ばず即座に `CallNextHookEx` へ通過させる。
- あわせて、`WM_KEYUP` / `WM_SYSKEYUP` では修飾キー状態を参照しないため、`GetCurrentModifiers` の呼び出しをキー押下メッセージ（`WM_KEYDOWN` / `WM_SYSKEYDOWN`）のみに限定する。

---

## 2. 設計・変更対象ファイル

### 2.1 `src/NoteShot/Services/HotkeyHookMatcher.cs`（編集）
- **`FrozenSet<int>` によるロックフリーな事前フィルタ保持**:
  - `System.Collections.Frozen.FrozenSet<int>` を用いた `private volatile FrozenSet<int> _monitoredVirtualKeys = FrozenSet<int>.Empty;` フィールドを追加する。
  - `SetBindings(IReadOnlyDictionary<CaptureMode, HotkeyGesture> bindings)` の `lock (_syncLock)` 内で、登録されたジェスチャーの `VirtualKey` 集合から `FrozenSet<int>` を再構築して `_monitoredVirtualKeys` へ代入する。
  - `Clear()` の `lock (_syncLock)` 内で `_monitoredVirtualKeys = FrozenSet<int>.Empty;` にリセットする。
- **高速判定メソッドの追加**:
  - `public bool IsMonitoredVirtualKey(int virtualKey)` を追加し、`return _monitoredVirtualKeys.Contains(virtualKey);` によりロックフリー・アロケーションフリー・O(1) で判定する。
  - `_swallowedVirtualKeys` は常に `_bindings` に登録された `VirtualKey` の部分集合であり、`SetBindings` / `Clear` 時に同期してクリアされるため、事前フィルタによってキー解放イベント（`KeyUp`）が取りこぼされることはない。

### 2.2 `src/NoteShot/Services/LowLevelKeyboardHook.cs`（編集）
- **テスト容易性のための `GetAsyncKeyState` 注入対応**:
  - コンストラクタに任意のテスト用引数 `Func<int, short>? getAsyncKeyState = null` を追加し、未指定時は既定値として `HotkeyNativeMethods.GetAsyncKeyState` を使用する（既存の呼び出し元との互換性を完全維持）。
  - `GetCurrentModifiers(uint flags)` および `IsKeyPressed(int virtualKey)` をインスタンスメソッド化し、注入された `_getAsyncKeyState` 経由でキー状態を取得する。
- **監視対象キーの事前フィルタリングとイベント評価メソッドの分離**:
  - `HookCallback` 内のキーイベント評価ロジックを `internal bool ProcessHookKeyEvent(int message, int virtualKey, uint flags)` として分離する（戻り値はイベントを消費してフックを打ち切る場合 `true`、通過させる場合 `false`）。
  - `ProcessHookKeyEvent` の先頭で `if (!_matcher.IsMonitoredVirtualKey(virtualKey))` を評価し、監視対象外キーの場合は `GetCurrentModifiers`（および `GetAsyncKeyState`）を一切呼び出さず即座に `false` を返す。
  - 監視対象キーかつキー押下メッセージ（`WM_KEYDOWN` / `WM_SYSKEYDOWN`）の場合のみ `GetCurrentModifiers(flags)` を呼び出す。キー解放メッセージ（`WM_KEYUP` / `WM_SYSKEYUP`）では `HotkeyModifiers.None` を渡して `_matcher.ProcessKeyEvent` を評価し、不要な修飾キー問い合わせを回避する。
  - `TriggeredMode` / `TriggeredGesture` が発火した場合は従来通り `DispatchHotkeyTriggered(mode, gesture)` を呼び出す。
  - `HookCallback` は `ProcessHookKeyEvent((int)wParam, (int)hookData.VkCode, hookData.Flags)` の結果が `true` なら `new nint(1)` を返し、それ以外は `HotkeyNativeMethods.CallNextHookEx(...)` を返す。

### 2.3 `src/NoteShot/NoteShot.csproj`（編集）
- `tests/NoteShot.Tests` から `LowLevelKeyboardHook.ProcessHookKeyEvent` を直接単体テストできるよう、以下を追加する：
  - `<ItemGroup><InternalsVisibleTo Include="NoteShot.Tests" /></ItemGroup>`

### 2.4 `tests/NoteShot.Tests/HotkeyHookMatcherTests.cs`（編集）
- `IsMonitoredVirtualKey` の単体テストを追加する：
  - 初期状態（バインド未登録時）は任意のキーで `false` を返すこと。
  - `SetBindings` で登録された `VirtualKey` に対してのみ `true` を返し、未登録キーや修飾キー単体（`LMenu`, `LControl`, `LShift`, `LWin` 等）に対して `false` を返すこと。
  - `SetBindings` によるバインド差し替え後、旧バインドのキーが `false`、新バインドのキーが `true` になること。
  - `Clear()` 実行後は登録済みだったキーも `false` になること。

### 2.5 `tests/NoteShot.Tests/LowLevelKeyboardHookTests.cs`（編集）
- テスト用 `getAsyncKeyState` カウンタ／スタブを用いた `ProcessHookKeyEvent` の単体テストを追加する：
  - 監視対象外キー（`A`, `LMenu`, `LControl` 等）の `WM_KEYDOWN` / `WM_KEYUP` / `WM_SYSKEYDOWN` 入力時に `ProcessHookKeyEvent` が `false` を返し、`getAsyncKeyState` が **0 回** しか呼ばれないこと。
  - 監視対象キー（`PrintScreen` 単体および `Alt`, `Shift`, `Ctrl`, `Ctrl+Shift` 修飾付き）入力時に正しく発火・イベント消費（`true`）されること。
  - 監視対象キー長押し時のキーリピート抑止と、`WM_KEYUP` / `WM_SYSKEYUP` での消費およびガード解除が維持されること（あわせて `WM_KEYUP` / `WM_SYSKEYUP` 時にも `getAsyncKeyState` が **0 回** であること）。

---

## 3. 検証計画
- `dotnet build`: 警告・エラー 0 でビルド成功すること。
- `dotnet test`: 既存テストおよび新規追加テストを含む全件が PASS すること。

---

## 4. バージョン・ドキュメント更新方針（PR 準備時）
- 性能改善（内部最適化）のため、PR 準備時に `Directory.Build.props` のバージョン 4 項目（`Version`, `InformationalVersion`, `AssemblyVersion`, `FileVersion`）を `0.9.0` → `0.9.1`（`0.9.1.0`）へパッチインクリメントする。
- `CHANGELOG.md` にエンドユーザー向けの改善項目を追記する。
