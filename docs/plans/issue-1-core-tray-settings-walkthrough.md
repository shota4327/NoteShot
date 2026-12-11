# Issue #1 検証報告: 単一インスタンス制御・タスクトレイ常駐・ポータブル設定管理

## 1. 実装概要
GitHub Issue #1 に対応し、NoteShot の常駐動作および設定管理の基盤を実装しました（バージョン `0.2.0`）。

1. **ポータブル設定モデル・管理（`Models/` / `Services/SettingsService`）**
   - `ImageSaveFormat`、`HotkeySettings`、`AppSettings` を新規実装し、保存先フォルダ、画像形式・JPEG 品質、ファイル名テンプレート、QR 自動読み取り、遅延秒数、履歴保持上限、ホットキー設定などの既定値および安全な正規化（範囲外・空白値の補正）を定義しました。
   - `SettingsService` により、実行ファイル同階層の `settings.json` の読み込み・一時ファイル経由のアトミック保存・JSON 破損時の既定値フォールバック・相対パスの保存先解決を実装しました。
2. **単一インスタンス制御（`Services/SingleInstanceService`）**
   - 名前付き `Mutex`（`Local\NoteShot_SingleInstance_Mutex`）による多重起動検知と、名前付きパイプ（`NoteShot_SingleInstance_Pipe`）によるプロセス間通知（`"SHOW"` コマンド送信・非同期受信）を実装しました。
3. **タスクトレイ常駐・ライフサイクル統合（`Services/TrayIconService` / `App` / `MainWindow`）**
   - `TrayIconService` にて埋め込みリソース `Assets\icon.ico` を適用した `NotifyIcon` とコンテキストメニュー（「ウィンドウを表示」「終了」）を実装しました（左クリックでもウィンドウ表示を要求）。
   - `App.xaml` を `ShutdownMode="OnExplicitShutdown"` へ変更し、`App.xaml.cs` で単一インスタンス制御・設定の初回生成および読み込み・トレイ管理・パイプ通知受信時の前面復帰を統合しました。
   - `MainWindow.xaml.cs` に `AllowClose` と `ShowAndActivate()` を追加し、通常の閉じる操作ではウィンドウを非表示にしてトレイ常駐を維持するよう実装しました。

---

## 2. 変更・新規作成ファイル一覧

| 種別 | パス | 内容 |
| :--- | :--- | :--- |
| 新規 | `src/NoteShot/Models/ImageSaveFormat.cs` | 保存画像形式の列挙型（PNG / JPEG） |
| 新規 | `src/NoteShot/Models/HotkeySettings.cs` | ホットキー設定モデルおよび正規化処理 |
| 新規 | `src/NoteShot/Models/AppSettings.cs` | アプリケーション設定モデルおよび正規化処理 |
| 新規 | `src/NoteShot/Services/SettingsService.cs` | `settings.json` の読み書き・フォールバック・パス解決 |
| 新規 | `src/NoteShot/Services/SingleInstanceService.cs` | 名前付き Mutex 制御と名前付きパイプ通信 |
| 新規 | `src/NoteShot/Services/TrayIconService.cs` | タスクトレイアイコン・コンテキストメニュー管理 |
| 編集 | `src/NoteShot/App.xaml` | `ShutdownMode="OnExplicitShutdown"` へ変更 |
| 編集 | `src/NoteShot/App.xaml.cs` | 起動フロー・単一インスタンス・設定・トレイ統合 |
| 編集 | `src/NoteShot/MainWindow.xaml.cs` | 閉じる時のトレイ格納および最前面復帰処理 |
| 新規 | `tests/NoteShot.Tests/SettingsServiceTests.cs` | 設定読み書き・正規化・フォールバック等の単体テスト |
| 新規 | `tests/NoteShot.Tests/SingleInstanceServiceTests.cs` | Mutex 排他・名前付きパイプ通信の単体テスト |
| 編集 | `Directory.Build.props` | バージョン 4 項目を `0.2.0`（`0.2.0.0`）へ更新 |
| 編集 | `CHANGELOG.md` | `[0.2.0]` リリースノート追記 |
| 編集 | `docs/PROJECT.md` | Phase 1 の該当 2 項目を完了（`[x]`）へ更新 |

---

## 3. ビルドおよびテスト検証結果

| 検証項目 | コマンド | 結果 |
| :--- | :--- | :--- |
| ビルド検証 | `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers` | 成功（警告 0、エラー 0） |
| 単体テスト | `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers` | 成功（合計 17 件: 合格 17、失敗 0、スキップ 0） |

- 内訳: 既存スモークテスト 3 件 + `SettingsServiceTests` 10 ケース（7 テストメソッド）+ `SingleInstanceServiceTests` 4 件

---

## 4. 実機・手動確認ポイント（ユーザー確認用）
- アプリケーション起動時、タスクトレイに NoteShot アイコン（`icon.ico`）が表示され、実行ファイル同階層に `settings.json` が生成されること。
- メインウィンドウ右上の `×` ボタンで閉じてもプロセスは終了せず、タスクトレイに常駐し続けること。
- トレイアイコンの左クリックまたは右クリックメニュー「ウィンドウを表示」でウィンドウが最前面に復帰し、「終了」でアプリケーションが完全終了すること。
- 起動中に再度 `NoteShot.exe` を起動すると、2 つ目のプロセスは即終了し、既存ウィンドウが前面表示されること。
