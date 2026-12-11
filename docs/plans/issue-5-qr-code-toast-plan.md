# Issue #5 実装計画: QRコード自動読み取り＆完了通知トースト

## 1. 目的とスコープ
GitHub Issue #5 に対応し、NoteShot（Phase 1）の残機能である「QRコード自動読み取り＆クリップボード自動コピー」および「完了通知トースト」を実装し、Phase 1（MVP）を完了する。

1. **オフライン QR コード自動読み取り（`QrCodeService`）**: `ZXing.Net`（Apache-2.0）と `RGBLuminanceSource` を用いて撮影画像内の QR コードをオフラインで自動解析・デコードする（`AppSettings.EnableQrAutoRead` で ON/OFF 切替可能、初期値 ON）。
2. **QR 検出時の自動処理と既存動作の両立**: QR コードが検出された場合はデコード文字列をテキストとしてクリップボードへ優先コピーしつつ、撮影画像はワークスペース（保存フォルダ）へ通常通り保存する。QR コードを含まない撮影や設定 OFF 時は、従来の画像自動保存・画像クリップボードコピー動作を一切妨げない。
3. **安全な URL 判定ロジック**: デコード文字列が有効な `http://` または `https://` の絶対 URL であるかを厳格に判定し、危険なスキーム（`javascript:`, `file:`, `cmd:` 等）を除外する。
4. **控えめな完了通知トースト（`ToastWindow` / `ToastViewModel`）**: 撮影完了時に画面右下（作業領域内・混在 DPI 対応）へフォーカスを奪わずにミニプレビュー付きトーストを表示する（`AppSettings.ShowCompletionNotification` で ON/OFF 切替可能、初期値 ON）。QR コード検出時は読み取り結果プレビューを表示し、URL の場合は「ブラウザで開く」ボタン（ユーザー操作時のみ既定ブラウザ起動）を提供する。
5. **単体テストの充実**: QR コードデコード・URL 判定・クリップボード優先連携・トースト配置計算・トースト ViewModel の xUnit 単体テストを `tests/NoteShot.Tests` に追加し、全件 PASS を確認する。

---

## 2. アーキテクチャ方針

### 2.1 QR コード解析サービス（`IQrCodeService` / `QrCodeService`）
- **ピクセル形式の安全な正規化**:
  - `CaptureService` が返す `BitmapSource` は GDI 経由で `Bgr32` 等になる場合があるため、入力画像の `Format` が `PixelFormats.Bgra32` 以外の場合は `FormatConvertedBitmap` で `PixelFormats.Bgra32` へ変換してから `CopyPixels` でピクセル配列を取得する。
  - 幅または高さが極端に小さい画像（例: 10px 未満）は早期に `null` を返して安全にスキップする。
- **ZXing.Net デコード設定**:
  - `RGBLuminanceSource(pixels, width, height, RGBLuminanceSource.BitmapFormat.BGRA32)` を生成し、`BarcodeReaderGeneric` へ渡す。
  - `AutoRotate = true`、`Options.PossibleFormats = [BarcodeFormat.QR_CODE]`、`Options.TryHarder = true`、`Options.TryInverted = true`（ダークテーマや白黒反転 QR にも対応）を設定する。
  - 解析中に予期しない例外が発生した場合でも撮影・保存フローを中断させないよう安全に捕捉し、`null` を返す。
- **URL 判定の厳格化（`QrCodeService.TryParseHttpUrl`）**:
  - デコード文字列の前後空白を除去した上で `Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri)` を実行し、`uri.Scheme` が `Uri.UriSchemeHttp` または `Uri.UriSchemeHttps` かつ `!string.IsNullOrWhiteSpace(uri.Host)` を満たす場合のみ有効な URL と判定する。

### 2.2 キャプチャ後処理フローの拡張（`CaptureCoordinator` / `IClipboardService`）
- **`IClipboardService` の拡張**:
  - 既存の `TrySetImage(BitmapSource image)` に加え、`bool TrySetText(string text)` を追加する。
  - `ClipboardService` 内で UI スレッドディスパッチと一時競合リトライ（最大 5 回・25ms 間隔）を共通ヘルパー化し、テキスト・画像双方を安全にコピーできるようにする。
- **`CaptureResult` の拡張（後方互換維持）**:
  - 末尾にデフォルト値付きプロパティとして `QrCodeResult? QrCode = null` および `bool QrCodeCopiedToClipboard = false` を追加する（既存呼び出し元・テストへの影響を最小化）。
- **`CaptureCoordinator` の処理順序**:
  1. 撮影を実行し、キャンセルや失敗（`null`）時は副作用なしで終了する。
  2. 撮影画像を保存フォルダへ通常通り保存する（QR 有無にかかわらず必ず保存）。
  3. `settings.EnableQrAutoRead` が `true` かつ `IQrCodeService` が登録されている場合、`Decode(captured.Image)` を実行する。
  4. **QR 検出時**: `_clipboardService.TrySetText(qrCode.Text)` でテキストをクリップボードへ優先コピーする（画像コピーによる上書きを防ぐため `TrySetImage` は呼ばない）。`QrCodeCopiedToClipboard` に結果を記録し、`CopiedToClipboard`（画像コピーフラグ）は `false` とする。
  5. **QR 未検出または設定 OFF 時**: 従来通り `settings.CopyImageToClipboard` が `true` の場合に `_clipboardService.TrySetImage(captured.Image)` を実行する。
  6. `LastCaptureResult` を更新し、`settings.ShowCompletionNotification` が `true` であれば `INotificationService.ShowCaptureCompleted(completedResult)` を呼び出す。

### 2.3 完了通知トースト（`ToastWindow` / `ToastViewModel` / `ToastNotificationService`）
- **控えめで作業を邪魔しないウィンドウ制御**:
  - `WindowStyle="None"`, `AllowsTransparency="True"`, `ResizeMode="NoResize"`, `ShowInTaskbar="False"`, `Topmost="True"`, `ShowActivated="False"` を設定し、表示時に作業中アプリのフォーカスを奪わない。
  - `OnSourceInitialized` で Win32 拡張スタイル `WS_EX_TOOLWINDOW` を付与し、`Alt + Tab` のウィンドウ切替一覧へ表示されないようにする。
  - 連続撮影時に通知が画面上に積み上がらないよう、表示中のトーストがある場合は即座に閉じて最新 1 件へ差し替える（シングル・リプレース方式）。
- **混在 DPI・マルチモニター対応の右下配置（`ToastPositionCalculator`）**:
  - カーソル所在モニター（取得不可時はプライマリモニター）の作業領域（`MonitorInfo.WorkArea`：タスクバー除外済み）の右下に一定マージン（16 DIP）を空けて配置する純粋計算ロジックを分離する。
  - 計算した物理矩形を対象モニターの実効 DPI スケールに基づいて `SetWindowPos`（`SWP_NOACTIVATE | SWP_SHOWWINDOW`）で適用し、100%〜200% 混在 DPI や負座標モニター環境でもタスクバー直上へ正確に配置する。
- **デザインと操作性**:
  - `CaptureOverlayWindow` の HUD と統一感のあるコンパクトなダークカードデザイン（幅 360 DIP、角丸、控えめな枠線・影）とする。
  - 左側に撮影画像の縮小サムネイル（`Stretch="Uniform"`）、右側に状態タイトル・詳細テキスト・アクションボタンを配置する。
  - **通常撮影時**: 「キャプチャを保存しました」＋サイズ（`W × H px`）・ファイル名・コピー状態を表示し、「開く」（既定ビューアー起動）ボタンを提供。
  - **QR コード検出時**: 「QRコードを読み取り・コピーしました」（コピー失敗時は「QRコードを読み取りました」）＋読み取り内容プレビュー（ツールチップで全文確認可）を表示し、URL の場合は「ブラウザで開く」ボタン（ユーザー操作時のみ `IExternalLauncherService.TryOpenUrl` を実行）を表示する。あわせて「画像をコピー」ボタンも備え、QR 検出後に撮影画像自体を貼り付けたい場合にも対応する。
  - **自動クローズとホバー一時停止**: 通常時は 4 秒、QR 検出時は 6 秒で自動クローズする。マウスカーソルがトースト上にある間はタイマーを一時停止し、カーソルが離れたら再開する。閉じるボタン（×）で即時終了できる。
  - **リソース解放**: ウィンドウクローズ時およびアプリ終了時（`App.OnExit`）にタイマー停止・イベント購読解除・ウィンドウ解放を確実に実行する。

---

## 3. 変更・新規作成対象ファイル一覧

### 3.1 Models（`src/NoteShot/Models/`）
1. `src/NoteShot/Models/QrCodeResult.cs`（新規）
   - QR コード解析結果（`Text`, `IsUrl`, `Url`）を保持する不変レコードを定義する。
2. `src/NoteShot/Models/CaptureResult.cs`（編集）
   - 末尾にオプション引数として `QrCodeResult? QrCode = null`、`bool QrCodeCopiedToClipboard = false` を追加する。

### 3.2 Native（`src/NoteShot/Native/`）
3. `src/NoteShot/Native/CaptureNativeMethods.cs`（編集）
   - `ToastWindow` へ `WS_EX_TOOLWINDOW` を付与するための `SetWindowLongW`（必要に応じて 64bit 安全な `SetWindowLongPtr` / `GetWindowLongPtr` ラッパー）を追加する。

### 3.3 Services（`src/NoteShot/Services/`）
4. `src/NoteShot/Services/QrCodeService.cs`（新規）
   - `IQrCodeService` インターフェースおよび `ZXing.Net` + `RGBLuminanceSource` によるオフライン QR コード解析・`TryParseHttpUrl` を実装する。
5. `src/NoteShot/Services/ClipboardService.cs`（編集）
   - `IClipboardService` へ `TrySetText(string text)` を追加し、`ClipboardService` にリトライ付きテキストコピーを実装する。
6. `src/NoteShot/Services/ExternalLauncherService.cs`（新規）
   - `IExternalLauncherService` インターフェースおよび既定ブラウザでの安全な URL 起動（`http`/`https` 再検証付き）・既定ビューアーでの画像ファイル起動を実装する。
7. `src/NoteShot/Services/ToastPositionCalculator.cs`（新規）
   - 対象モニターの `WorkArea`・DPI・トースト論理サイズから右下配置の物理矩形を算出する純粋ロジックを実装する。
8. `src/NoteShot/Services/ToastNotificationService.cs`（新規）
   - `INotificationService` インターフェース（`IDisposable` 継承）および `ToastWindow` の生成・UI スレッドディスパッチ・差し替え表示・終了時解放を管理するサービスを実装する。
9. `src/NoteShot/Services/CaptureCoordinator.cs`（編集）
   - オプション引数 `IQrCodeService?`・`INotificationService?` を追加し、QR 自動読み取り・クリップボード優先コピー・完了通知連携を統合する。

### 3.4 ViewModels（`src/NoteShot/ViewModels/`）
10. `src/NoteShot/ViewModels/ToastViewModel.cs`（新規）
    - `ObservableObject`（`CommunityToolkit.Mvvm`）ベースのトースト表示状態・自動クローズ時間・アクションコマンド（`OpenUrlCommand`, `CopyImageCommand`, `OpenFileCommand`, `CloseCommand`）・`CloseRequested` イベントを実装する。

### 3.5 Views（`src/NoteShot/Views/`）
11. `src/NoteShot/Views/ToastWindow.xaml`（新規）
    - 画面右下表示用のコンパクトなダークカード型トースト UI（サムネイル、タイトル、詳細／QR テキスト、アクションボタン、閉じるボタン）を定義する。
12. `src/NoteShot/Views/ToastWindow.xaml.cs`（新規）
    - `WS_EX_TOOLWINDOW` 適用、`SetWindowPos` による右下配置、フェードアニメーション、`DispatcherTimer` による自動クローズとホバー一時停止、終了時の確実な購読解除を実装する。

### 3.6 アプリケーション統合（`src/NoteShot/`）
13. `src/NoteShot/App.xaml.cs`（編集）
    - `QrCodeService`, `ExternalLauncherService`, `ToastNotificationService` を初期化して `CaptureCoordinator` へ接続し、`OnExit` で `ToastNotificationService` を破棄する。

### 3.7 単体テスト（`tests/NoteShot.Tests/`）
14. `tests/NoteShot.Tests/QrCodeServiceTests.cs`（新規）
    - `ZXing.Net` で動的生成した QR コード画像（通常・反転・URL・日本語・非 BGRA32 形式）のデコード成功、QR 非含有画像・極小画像での `null` 返却、および `TryParseHttpUrl` の正常系・異常系（危険スキーム除外含む）テストを追加する。
15. `tests/NoteShot.Tests/ToastPositionCalculatorTests.cs`（新規）
    - 100% / 150% / 200% DPI、負座標モニター、タスクバー考慮済み `WorkArea` における右下配置計算のテストを追加する。
16. `tests/NoteShot.Tests/ToastViewModelTests.cs`（新規）
    - 通常撮影時・QR テキスト検出時・QR URL 検出時・QR コピー失敗時の各プロパティとコマンド実行（ブラウザ起動・画像再コピー・ファイル起動・クローズ要求）のテストを追加する。
17. `tests/NoteShot.Tests/CaptureCoordinatorTests.cs`（編集）
    - 既存テストの `IClipboardService` 拡張対応に加え、QR 自動読み取り ON/OFF・QR 検出時のテキストコピー優先＆画像コピー抑止・QR 未検出時の従来動作維持・完了通知 ON/OFF 時の呼び出し有無テストを追加する。

### 3.8 バージョン・ドキュメント同期（実装完了時に更新）
18. `Directory.Build.props`
    - 新機能追加に伴いバージョン 4 項目（`Version`, `InformationalVersion`, `AssemblyVersion`, `FileVersion`）を `0.5.0` → `0.6.0`（`0.6.0.0`）へ更新する。
19. `CHANGELOG.md`
    - エンドユーザー向け記述として `## [0.6.0] - 2026-12-11` セクションを追加し、最上部に空の `## [Unreleased]` を配置する。
20. `docs/PROJECT.md`
    - Phase 1 の「QRコード自動読み取り（`ZXing.Net`）＆読み取り結果のクリップボード自動コピー」および「完了通知トースト（プレビュー表示・QR読み取り結果／URL開くボタン）」を `[x]` へ更新する。
21. `docs/plans/issue-5-qr-code-toast-walkthrough.md`（新規）
    - 実装・テスト検証完了後に検証報告を作成する。

---

## 4. 検証計画
1. `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers`
   - 警告 0・エラー 0 でビルドが成功すること。
2. `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers`
   - 既存テストおよび新規追加テストがすべて 100% PASS すること。
3. 実機・動作確認観点（ユーザー確認用）
   - URL を含む QR コードを撮影した際、画像が保存フォルダへ通常保存されつつ、URL テキストがクリップボードへ自動コピーされ、画面右下のトーストにサムネイル・URL プレビュー・「ブラウザで開く」ボタンが表示されること。
   - 「ブラウザで開く」ボタンを押したときのみ既定ブラウザが開き、押さなければ自動起動しないこと。
   - URL 以外のテキストを含む QR コードを撮影した際、テキストがクリップボードへコピーされ、「ブラウザで開く」ボタンが表示されないこと。
   - QR コードを含まない通常のスクリーンショット撮影では、従来通り画像が保存およびクリップボードへコピーされ、通常トーストが表示されること。
   - トースト表示時に作業中ウィンドウのフォーカスが奪われず、ホバー中は自動消去が一時停止し、連続撮影時は最新通知へ差し替わること。
   - `settings.json` で `EnableQrAutoRead` / `ShowCompletionNotification` を `false` にした場合に各機能が確実に無効化されること。
