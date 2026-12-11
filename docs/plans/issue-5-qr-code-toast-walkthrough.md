# Issue #5 検証報告: QRコード自動読み取り＆完了通知トースト

## 1. 実装概要
GitHub Issue #5 に基づき、NoteShot（Phase 1）の残機能であるオフライン QR コード自動読み取り＆クリップボード自動コピー機能、および画面右下プレビュー付き完了通知トーストを実装しました。

### 1.1 QR コード自動読み取りとクリップボード連携
- **`QrCodeResult` (`src/NoteShot/Models/QrCodeResult.cs`) / `CaptureResult` (`src/NoteShot/Models/CaptureResult.cs`)**:
  - 解析されたテキスト、URL 判定フラグ、`Uri` を保持する `QrCodeResult` レコードを追加し、`CaptureResult` に `QrCode` と `QrCodeCopiedToClipboard` を追加しました。
- **`QrCodeService` (`src/NoteShot/Services/QrCodeService.cs`)**:
  - `ZXing.Net`（Apache-2.0）と `RGBLuminanceSource` を用い、`PixelFormats.Bgra32` へ安全に変換した上でオフライン QR コード解析を実行します（`AutoRotate = true`, `TryHarder = true`, `TryInverted = true`）。
  - `TryParseHttpUrl` により、前後の空白除去と絶対 URL 解析を行い、`http://` / `https://` かつホスト名が有効な URL のみを安全な URL と判定します（`javascript:` や `file:` 等の危険なスキームは除外）。
- **`ClipboardService` (`src/NoteShot/Services/ClipboardService.cs`)**:
  - `IClipboardService` へ `TrySetText(string text)` を追加し、画像コピーと共通の一時競合リトライ付き STA ディスパッチでテキストコピーを行えるようにしました。
- **`CaptureCoordinator` (`src/NoteShot/Services/CaptureCoordinator.cs`)**:
  - 撮影画像を通常通り保存した後、`EnableQrAutoRead` が有効であれば QR コード解析を実行します。
  - QR コードが検出された場合はテキストのクリップボードコピーを優先し（画像コピーによる上書きを行わない）、未検出または無効時は従来通り画像コピーを実行します。
  - `ShowCompletionNotification` が有効な場合は `INotificationService.ShowCaptureCompleted` を呼び出します。

### 1.2 完了通知トーストと外部起動連携
- **`ExternalLauncherService` (`src/NoteShot/Services/ExternalLauncherService.cs`)**:
  - ユーザーが明示的に操作したときに限り、再検証済み `http://` / `https://` URL を既定ブラウザで起動し、保存済み画像ファイルを既定ビューアーで開きます。
- **`ToastPositionCalculator` (`src/NoteShot/Services/ToastPositionCalculator.cs`)**:
  - 対象モニターのタスクバー除外済み作業領域（`WorkArea`）と実効 DPI に基づき、混在 DPI・負座標マルチモニター環境でも画面右下へ正確に配置する物理座標を計算します。
- **`ToastViewModel` (`src/NoteShot/ViewModels/ToastViewModel.cs`)**:
  - 通常撮影・QR 検出（コピー成否、URL/非 URL）・操作フィードバックの各状態とコマンド（`OpenUrlCommand`, `CopyImageCommand`, `OpenFileCommand`, `CloseCommand`）を実装しました。
- **`ToastWindow` (`src/NoteShot/Views/ToastWindow.xaml`, `ToastWindow.xaml.cs`) & `ToastNotificationService` (`src/NoteShot/Services/ToastNotificationService.cs`)**:
  - `ShowActivated="False"` および `WS_EX_TOOLWINDOW` により作業中アプリのフォーカスを奪わず `Alt+Tab` にも表示しない控えめなダークカード型トーストを実装しました。
  - 連続撮影時は表示中トーストを即座に差し替え、マウスホバー中は自動クローズタイマー（通常 4 秒／QR 検出時 6 秒）を一時停止します。
- **`App.xaml.cs` (`src/NoteShot/App.xaml.cs`)**:
  - `QrCodeService`、`ExternalLauncherService`、`ToastNotificationService` を生成して `CaptureCoordinator` へ接続し、終了時に通知サービスを破棄するよう統合しました。

### 1.3 バージョン・ドキュメント同期
- `Directory.Build.props` のバージョン 4 項目を `0.5.0` → `0.6.0`（`0.6.0.0`）へ更新しました。
- `CHANGELOG.md` に `[0.6.0]` セクション（エンドユーザー向け表記）を追加し、最上部に空の `[Unreleased]` を配置しました。
- `docs/PROJECT.md` の Phase 1 完了項目（QR コード自動読み取り、完了通知トースト）を `[x]` へ更新しました。

---

## 2. ビルド・単体テスト検証結果

| 検証項目 | 実行コマンド | 結果 |
| :--- | :--- | :--- |
| ソリューションビルド | `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers` | 成功（警告 0・エラー 0） |
| 全単体テスト | `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers` | 成功（合計 167 件: 合格 167、失敗 0、スキップ 0） |

### 主な追加・更新テストケース
- `tests/NoteShot.Tests/QrCodeServiceTests.cs`: URL / 日本語テキスト / 白黒反転 / `Bgr24` 変換のデコード、QR 非含有・極小画像の `null` 返却、`TryParseHttpUrl` の各種正常・異常スキーム検証。
- `tests/NoteShot.Tests/ToastPositionCalculatorTests.cs`: 100% / 150% / 200% DPI、タスクバー考慮済み `WorkArea`、負座標モニター、大きいサイズ指定時のクランプ動作検証。
- `tests/NoteShot.Tests/ToastViewModelTests.cs`: 通常撮影・QR URL・長文非 URL の状態構築と各コマンド（ブラウザ起動・画像コピー・ファイル起動・クローズ要求）検証。
- `tests/NoteShot.Tests/CaptureCoordinatorTests.cs`: QR 検出時の画像保存＋テキストコピー優先＋通知、QR 未検出時の従来画像コピー維持、QR 自動読み取り／通知無効時およびキャンセル時の副作用なし検証。

---

## 3. 実機・動作確認チェックリスト（ユーザー確認用）
- [ ] Web URL を含む QR コードを撮影した際、画像が `Captures\` へ保存されつつ、URL がクリップボードへコピーされ、右下のトーストにプレビューと「ブラウザで開く」ボタンが表示されること
- [ ] 「ブラウザで開く」ボタンを押したときのみ既定ブラウザが開き、押さなければ自動起動しないこと
- [ ] URL 以外の文字列の QR コードを撮影した際、文字列がクリップボードへコピーされ、「ブラウザで開く」ボタンが表示されないこと
- [ ] QR コードを含まない通常撮影では、画像が保存およびクリップボードへコピーされ、通常トーストが表示されること
- [ ] トースト表示時に作業中アプリのフォーカスが奪われず、カーソルを乗せている間は自動消去されず、連続撮影時に最新 1 件へ差し替わること
