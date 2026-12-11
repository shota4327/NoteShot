# Issue #2 検証報告: グローバルホットキー登録＆Windows 11 PrintScreen 低レベルフック対応

## 1. 実装概要
GitHub Issue #2 に対応し、NoteShot（Phase 1）のグローバルホットキー基盤および Windows 11 環境における `PrintScreen` 競合回避機構を実装しました（バージョン `0.3.0`）。

1. **Win32 P/Invoke・安全ハンドル管理（`Native/`）**
   - `VirtualKeyCodes` に主要仮想キーコード定数を定義し、`SafeHookHandle`（`SafeHandleZeroOrMinusOneIsInvalid` 派生）および `HotkeyNativeMethods` により `RegisterHotKey` / `UnregisterHotKey` と `SetWindowsHookExW`（`WH_KEYBOARD_LL`）の安全な管理を実現しました。
2. **ドメインモデル・パース・競合検出（`Models/` / `Services/`）**
   - `CaptureMode`、`HotkeyModifiers`、`HotkeyGesture`、および登録結果サマリ・競合・イベント引数モデル（`HotkeyRegistrationModels.cs`）を実装しました。
   - `HotkeyParser` により `Ctrl+Shift+PrintScreen` 等の文字列と `HotkeyGesture` の双方向変換（エイリアス許容、空白・順序正規化、不正構文・重複修飾・複数キー拒否）を実装しました。
   - `HotkeyConflictDetector` により設定値からのバインド構築、構文エラー分類、およびモード間重複（競合）検出を実装しました。
3. **ハイブリッド登録・低レベルフック・ライフサイクル統合（`Services/` / `App.xaml.cs`）**
   - `HotkeyHookMatcher` と `LowLevelKeyboardHook` により、`UseLowLevelKeyboardHook` が有効かつ `PrintScreen` を含むホットキーを `WH_KEYBOARD_LL` で捕捉し、OS 側（Snipping Tool）へ伝播させず消費するようにしました。`WM_SYSKEYDOWN`（`Alt+PrintScreen`）、長押しオートリピート抑止、`WM_KEYUP` / `WM_SYSKEYUP` 消費、修飾キー固着防止、および WPF `Dispatcher.BeginInvoke` による非同期イベント通知に対応しています。
   - `Win32HotkeyRegistrar` により、メッセージ専用 `HwndSource`（`HWND_MESSAGE`）を用いた `RegisterHotKey`（`MOD_NOREPEAT` 付与）と `WM_HOTKEY` 受信を実装しました（`StartMinimizedToTray` 時も `MainWindow` のハンドルに依存せず安定動作します）。
   - `HotkeyService` で上記を統合し、`App.xaml.cs` の `OnStartup` で登録、`OnExit` でイベント購読解除と `Dispose()` による全解除を徹底しました。

---

## 2. 変更・新規作成ファイル一覧

| 種別 | パス | 内容 |
| :--- | :--- | :--- |
| 新規 | `src/NoteShot/Native/VirtualKeyCodes.cs` | Win32 仮想キーコード定数 |
| 新規 | `src/NoteShot/Native/SafeHookHandle.cs` | `HHOOK` 用 `SafeHandle` ラッパー |
| 新規 | `src/NoteShot/Native/HotkeyNativeMethods.cs` | `RegisterHotKey` / `WH_KEYBOARD_LL` 等の P/Invoke 定義 |
| 新規 | `src/NoteShot/Models/CaptureMode.cs` | キャプチャモード列挙型 |
| 新規 | `src/NoteShot/Models/HotkeyModifiers.cs` | ホットキー修飾キー `[Flags]` 列挙型 |
| 新規 | `src/NoteShot/Models/HotkeyGesture.cs` | 不変ジェスチャー値オブジェクト |
| 新規 | `src/NoteShot/Models/HotkeyRegistrationModels.cs` | 競合・失敗・サマリ・イベント引数モデル |
| 新規 | `src/NoteShot/Services/HotkeyParser.cs` | ホットキー文字列パース・正規フォーマット |
| 新規 | `src/NoteShot/Services/HotkeyConflictDetector.cs` | バインド構築・モード間重複検出 |
| 新規 | `src/NoteShot/Services/HotkeyHookMatcher.cs` | フック一致判定・オートリピート抑止ロジック |
| 新規 | `src/NoteShot/Services/LowLevelKeyboardHook.cs` | `IKeyboardHook` および `WH_KEYBOARD_LL` 実装 |
| 新規 | `src/NoteShot/Services/Win32HotkeyRegistrar.cs` | `IHotkeyRegistrar` およびメッセージ専用 `HwndSource` 実装 |
| 新規 | `src/NoteShot/Services/HotkeyService.cs` | ハイブリッド統合ホットキーサービス |
| 編集 | `src/NoteShot/App.xaml.cs` | `HotkeyService` 初期化・イベントフック・終了時解放 |
| 新規 | `tests/NoteShot.Tests/HotkeyParserTests.cs` | パース・エイリアス・不正構文の単体テスト（24 ケース） |
| 新規 | `tests/NoteShot.Tests/HotkeyConflictDetectorTests.cs` | 競合検出・優先順位・分類の単体テスト（4 件） |
| 新規 | `tests/NoteShot.Tests/HotkeyHookMatcherTests.cs` | 一致判定・リピート抑止・SysKeyUp 消費の単体テスト（9 ケース） |
| 新規 | `tests/NoteShot.Tests/HotkeyServiceTests.cs` | ハイブリッド振り分け・失敗記録・再登録・Dispose の単体テスト（8 件） |
| 編集 | `Directory.Build.props` | バージョン 4 項目を `0.3.0`（`0.3.0.0`）へ更新 |
| 編集 | `CHANGELOG.md` | `[0.3.0]` リリースノート追記 |
| 編集 | `docs/PROJECT.md` | Phase 1「グローバルホットキー登録および Windows 11 `PrintScreen` 低レベルフック対応」を `[x]` へ更新 |

---

## 3. ビルドおよびテスト検証結果

| 検証項目 | コマンド | 結果 |
| :--- | :--- | :--- |
| ビルド検証 | `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers` | 成功（警告 0、エラー 0） |
| 単体テスト | `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers` | 成功（合計 62 件: 合格 62、失敗 0、スキップ 0） |

- 内訳: 既存テスト 17 件 + 新規テスト 45 件（`HotkeyParserTests` 24 件、`HotkeyConflictDetectorTests` 4 件、`HotkeyHookMatcherTests` 9 件、`HotkeyServiceTests` 8 件）

---

## 4. 実機・手動確認ポイント（ユーザー確認用）
- Windows 11 環境で NoteShot 起動中に `PrintScreen`、`Alt + PrintScreen`、`Shift + PrintScreen`、`Ctrl + PrintScreen`、`Ctrl + Shift + PrintScreen` を押下した際、OS 標準の Snipping Tool が起動せず NoteShot 側で捕捉されること（なお、実際の撮影処理自体は後続の Issue #3 / #4 で接続されます）。
- トレイアイコンの「終了」でアプリを終了した直後、`PrintScreen` キーやカスタムホットキーのフック・登録がすべて解除され、Windows 標準の挙動へ正常に戻ること。
