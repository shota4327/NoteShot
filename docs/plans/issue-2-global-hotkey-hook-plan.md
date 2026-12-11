# Issue #2 実装計画: グローバルホットキー登録＆Windows 11 PrintScreen 低レベルフック対応

## 1. 目的とスコープ
GitHub Issue #2 に対応し、NoteShot（Phase 1）のグローバルホットキー基盤として以下の機能を実装する。

1. **グローバルホットキー管理（`RegisterHotKey` / `UnregisterHotKey`）**: Win32 API によるシステム全体のホットキー登録・解除および `WM_HOTKEY` 受信を管理する `HotkeyService` を実装する。
2. **Windows 11 `PrintScreen` 競合回避（低レベルキーボードフック `WH_KEYBOARD_LL`）**: Windows 11 環境で OS 標準の Snipping Tool が `PrintScreen` キーを占有する問題を回避するため、`SetWindowsHookExW`（`WH_KEYBOARD_LL`）による安全な捕捉とイベント抑止を実装する。
3. **ホットキー文字列のパース・正規化・競合判定**: 修飾キー＋キー組み合わせの文字列パース・正規フォーマット出力（`HotkeyParser`）およびモード間重複・不正設定の検出ロジック（`HotkeyConflictDetector`）を実装する。
4. **確実な終了処理とリソース解放**: `SafeHandle` 派生型および `IDisposable` により、アプリ終了時や設定再読込時にすべてのフックとホットキー登録を漏れなく解除する。
5. **単体テストの追加**: パース、競合判定、フック判定（リピート抑止・`WM_SYSKEYDOWN` 等）、および `HotkeyService` のルーティング・エラー記録・解放処理に関する xUnit テストを `tests/NoteShot.Tests` に追加する。

---

## 2. アーキテクチャ方針

### 2.1 ハイブリッド登録方式（`RegisterHotKey` + `WH_KEYBOARD_LL`）
- `HotkeySettings.UseLowLevelKeyboardHook == true`（既定値）の場合、`PrintScreen`（`VK_SNAPSHOT = 0x2C`）を含むホットキー（単体および `Alt` / `Shift` / `Ctrl` 修飾付き）は低レベルキーボードフック（`WH_KEYBOARD_LL`）で捕捉し、OS 側（Snipping Tool）へ伝播させずにイベントを消費する。
- `PrintScreen` 以外のカスタムホットキー（例: `Ctrl+Alt+R`）や `UseLowLevelKeyboardHook == false` の場合は、Win32 `RegisterHotKey`（`MOD_NOREPEAT` 付与）で登録する。
- 登録対象のホットキーに低レベルフック対象が 1 つも含まれない場合は `WH_KEYBOARD_LL` をインストールせず、最小フットプリントを維持する。

### 2.2 メッセージ専用ウィンドウ（`HwndSource` / `HWND_MESSAGE`）の採用
- `StartMinimizedToTray = true` での起動直後は `MainWindow` のウィンドウハンドル（HWND）が未生成であるため、`MainWindow` の HWND に依存しない設計とする。
- `Win32HotkeyRegistrar` 内部にメッセージ専用の `HwndSource`（`ParentWindow = HWND_MESSAGE (-3)`）を生成し、`WM_HOTKEY` を安定して受信する。

### 2.3 低レベルフックの安全性・Windows 11 対策
- `WH_KEYBOARD_LL` のコールバックデリゲートはインスタンスフィールドに保持し、GC 回収による `CallbackOnCollectedDelegate` を防止する。
- `HHOOK` は `SafeHookHandle : SafeHandleZeroOrMinusOneIsInvalid` でラップし、デストラクタ／`Dispose()` を通じて `UnhookWindowsHookEx` による解放を保証する。
- `Alt+PrintScreen` 押下時は `WM_SYSKEYDOWN` として通知されるため、`WM_KEYDOWN` と `WM_SYSKEYDOWN` の双方を処理する。
- 長押しによるオートリピート多重発火を防ぐため押下中キーを追跡し、対応する `WM_KEYUP` / `WM_SYSKEYUP` も消費した上でリピートガードを解除する（修飾キーのキーアップは消費せず、OS 側のキー固着を防止する）。
- OS によるフックタイムアウト強制解除を回避するため、フックコールバック内は O(1) の一致判定のみを行い、イベント発火は WPF `Dispatcher.BeginInvoke` で非同期ディスパッチする。

### 2.4 テスタビリティ（DI / 抽象化）
- `RegisterHotKey` / `UnregisterHotKey` および低レベルフックの操作を薄いインターフェース（`IHotkeyRegistrar`, `IKeyboardHook`）へ分離し、テスト環境で実 Win32 フックを張らずに `HotkeyService` のルーティング、再登録、失敗記録、解放処理を検証できるようにする。

---

## 3. 変更・新規作成対象ファイル一覧

### 3.1 Native（`src/NoteShot/Native/`）
1. `src/NoteShot/Native/VirtualKeyCodes.cs`（新規）
   - Win32 仮想キーコード定数（`VK_SNAPSHOT`、左右修飾キー、`F1`〜`F24` 等）を定義する。
2. `src/NoteShot/Native/SafeHookHandle.cs`（新規）
   - `SafeHandleZeroOrMinusOneIsInvalid` を継承し、`ReleaseHandle()` で `UnhookWindowsHookEx` を確実に呼び出す `SafeHandle` ラッパーを実装する。
3. `src/NoteShot/Native/HotkeyNativeMethods.cs`（新規）
   - `RegisterHotKey`, `UnregisterHotKey`, `SetWindowsHookExW`, `UnhookWindowsHookEx`, `CallNextHookEx`, `GetAsyncKeyState`, `GetModuleHandleW`, `KbdLlHookStruct`, `WM_HOTKEY`, `WH_KEYBOARD_LL`, `MOD_NOREPEAT` 等の P/Invoke 定義を集約する。

### 3.2 Models（`src/NoteShot/Models/`）
4. `src/NoteShot/Models/CaptureMode.cs`（新規）
   - キャプチャモード列挙型 `CaptureMode`（`Region`, `ActiveWindow`, `FullScreen`, `LastRegion`, `DelayedCapture`）を定義する。
5. `src/NoteShot/Models/HotkeyModifiers.cs`（新規）
   - `[Flags]` 属性付き列挙型 `HotkeyModifiers`（`None`, `Alt`, `Control`, `Shift`, `Win`）を定義する。
6. `src/NoteShot/Models/HotkeyGesture.cs`（新規）
   - 修飾キーと仮想キーコードを保持する不変値オブジェクト `readonly record struct HotkeyGesture(HotkeyModifiers Modifiers, int VirtualKey)`（`IsPrintScreen` プロパティ、正規化文字列表現 `ToString()`）を実装する。
7. `src/NoteShot/Models/HotkeyRegistrationModels.cs`（新規）
   - 競合情報・失敗理由・登録結果サマリ・イベント引数（`HotkeyConflict`, `HotkeyFailureReason`, `HotkeyRegistrationFailure`, `HotkeyRegistrationSummary`, `HotkeyTriggeredEventArgs`）を定義する。

### 3.3 Services（`src/NoteShot/Services/`）
8. `src/NoteShot/Services/HotkeyParser.cs`（新規）
   - ホットキー文字列と `HotkeyGesture` の相互変換を実装する。
   - エイリアス（例: `PrtSc`, `PrintScreen`, `Ctrl`/`Control`, `Win`/`Windows`）、大文字小文字、前後空白を許容しつつ、不正構文・重複修飾・修飾キーのみ・複数メインキーを拒否する。
   - 正規フォーマットは `Ctrl+Alt+Shift+Win+Key` 順で統一する。
9. `src/NoteShot/Services/HotkeyConflictDetector.cs`（新規）
   - `HotkeySettings` からのバインド一覧構築（`BuildBindings`）、モード間重複検出（`DetectConflicts`）、および有無判定（`HasConflict`）を実装する。
10. `src/NoteShot/Services/HotkeyHookMatcher.cs`（新規）
    - `WH_KEYBOARD_LL` のキー押下判定・長押しリピート抑止・`WM_KEYUP`/`WM_SYSKEYUP` 消費を扱う純粋ロジッククラスを実装する（Win32 非依存で単体テスト可能）。
11. `src/NoteShot/Services/LowLevelKeyboardHook.cs`（新規）
    - `IKeyboardHook` 実装として `WH_KEYBOARD_LL` のインストール・解除、`GetAsyncKeyState` による現在修飾状態取得、`HotkeyHookMatcher` 連携、および `SafeHookHandle` による解放管理を行う。
12. `src/NoteShot/Services/Win32HotkeyRegistrar.cs`（新規）
    - `IHotkeyRegistrar` 実装としてメッセージ専用 `HwndSource`（`HWND_MESSAGE`）を管理し、`RegisterHotKey` / `UnregisterHotKey` および `WM_HOTKEY` メッセージ受信を行う。
13. `src/NoteShot/Services/HotkeyService.cs`（新規）
    - `RegisterFromSettings`, `UnregisterAll`, `Dispose`, `HotkeyTriggered` イベントを提供する統合サービスを実装する。

### 3.4 アプリケーション統合（`src/NoteShot/`）
14. `src/NoteShot/App.xaml.cs`（編集）
    - `OnStartup` にて `HotkeyService` を初期化し、`CurrentSettings.Hotkeys` に基づきグローバルホットキーを登録する。
    - `OnHotkeyTriggered` フックポイントを追加する（後続の Issue #3 / #4 にてキャプチャ実行処理へ接続）。
    - `OnExit` にて `HotkeyTriggered` の購読解除と `HotkeyService.Dispose()` を確実に実施する。

### 3.5 単体テスト（`tests/NoteShot.Tests/`）
15. `tests/NoteShot.Tests/HotkeyParserTests.cs`（新規）
    - 既定 5 キー、各種エイリアス、正規化順序出力、および不正文字列（空文字、重複修飾、修飾のみ、複数キー、未知キー等）の境界値テスト。
16. `tests/NoteShot.Tests/HotkeyConflictDetectorTests.cs`（新規）
    - 既定設定の無競合検証、完全一致および表記ゆれによる重複検出、`HasConflict`、不正文字列＋重複混在ケースのテスト。
17. `tests/NoteShot.Tests/HotkeyHookMatcherTests.cs`（新規）
    - `PrintScreen` 単体および `Alt` / `Shift` / `Ctrl` / `Ctrl+Shift` 修飾一致、長押しオートリピート抑止、`WM_SYSKEYDOWN` / `WM_KEYUP` / `WM_SYSKEYUP` 消費、未登録キー非消費のテスト。
18. `tests/NoteShot.Tests/HotkeyServiceTests.cs`（新規）
    - モック `IHotkeyRegistrar` / `IKeyboardHook` を用いたハイブリッドルーティング、低レベルフック OFF モード、登録失敗時の `HotkeyRegistrationSummary` エラー記録、再登録時の旧登録解除、`Dispose` の冪等性、およびイベント発火の検証。

### 3.6 バージョン・ドキュメント同期（実装完了時に更新）
19. `Directory.Build.props`
    - 新機能追加に伴いバージョン 4 項目（`Version`, `InformationalVersion`, `AssemblyVersion`, `FileVersion`）を `0.2.0` → `0.3.0`（`0.3.0.0`）へ更新する。
20. `CHANGELOG.md`
    - エンドユーザー向け記述として `## [0.3.0] - 2026-12-11` セクションを追加し、最上部に空の `## [Unreleased]` を維持する。
21. `docs/PROJECT.md`
    - Phase 1 の「グローバルホットキー登録および Windows 11 `PrintScreen` 低レベルフック対応」を `[x]` へ更新する。
22. `docs/plans/issue-2-global-hotkey-hook-walkthrough.md`（新規）
    - 実装・テスト検証完了後に検証報告を作成する。

---

## 4. 検証計画
1. `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers`
   - 警告 0・エラー 0 でビルドが成功すること。
2. `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers`
   - 既存テストおよび新規追加テスト（`HotkeyParserTests`, `HotkeyConflictDetectorTests`, `HotkeyHookMatcherTests`, `HotkeyServiceTests`）が 100% PASS すること。
3. 実機・動作確認観点（ユーザー確認用）
   - Windows 11 環境で `PrintScreen` / `Alt+PrintScreen` / `Shift+PrintScreen` / `Ctrl+PrintScreen` / `Ctrl+Shift+PrintScreen` を押下した際、Snipping Tool と競合せず捕捉されること。
   - タスクトレイの「終了」でアプリ終了後、OS 側で `PrintScreen` や他ホットキーが正常に復帰すること（フック・登録のリークがないこと）。
