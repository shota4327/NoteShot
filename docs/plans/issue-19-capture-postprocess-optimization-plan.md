# Issue #19 実装計画: キャプチャ後処理の非同期化・QR解析最適化・スナップショットメモリ解放

## 1. 目的とスコープ
GitHub Issue #19（`[性能改善] キャプチャ後処理の非同期化・QR解析最適化・スナップショットメモリ解放`）に対応し、スクリーンショット撮影後の体感レスポンス向上と常駐メモリ使用量の削減を実現する。

- `OverlaySelectionCalculator.CropFromSnapshot` で `CroppedBitmap` による元スナップショット（全画面数十 MB）の強参照保持を解消し、切り抜き領域のみの独立した `BitmapSource` を生成・`Freeze` する。
- `CaptureCoordinator.LastCaptureResult` でのフル解像度 `BitmapSource` 常時保持を見直し、軽量なメタデータのみを保持する `CaptureSummary` に置き換えて不要な大容量メモリ残留を防ぐ。
- `QrCodeService` で `PixelFormats.Bgr32` および `PixelFormats.Bgra32` を変換せずに直接扱い、`ArrayPool<byte>` の活用による LOH 割り当て削減および段階的スキャン（通常高速スキャン → 反転高速スキャン → 必要時のみ高負荷オプション）の最適化を行う。
- `CaptureCoordinator` の撮影後処理（PNG/JPEG エンコード保存、QRコード解析、履歴自動整理等）をバックグラウンド非同期処理化し、UI スレッドのブロックを解消する。
- 上記に関する単体テストを `tests/NoteShot.Tests` に追加・更新する。

---

## 2. 設計・変更対象ファイル

### 2.1 `src/NoteShot/Models/CaptureSummary.cs`（新規作成）
- **`BitmapSource` を保持しない軽量メタデータレコードの定義**:
  - `public sealed record CaptureSummary(PixelRect Bounds, CaptureMode Mode, string WindowTitle, DateTimeOffset CapturedAt, string? SavedFilePath, bool CopiedToClipboard, QrCodeResult? QrCode, bool QrCodeCopiedToClipboard)` を定義する。
  - `CaptureResult` から軽量メタデータを生成するファクトリメソッド `public static CaptureSummary FromResult(CaptureResult result)` を提供する。

### 2.2 `src/NoteShot/Services/OverlaySelectionCalculator.cs`（編集）
- **`CropFromSnapshot` での独立 `BitmapSource` 生成**:
  - `CroppedBitmap` は元画像（仮想デスクトップ全体のフル解像度スナップショット）への参照を保持し続けるため使用を廃止する。
  - `snapshot.Format.BitsPerPixel` から切り抜き領域に必要なストライドおよびバイト数を算出し、`ArrayPool<byte>.Shared.Rent(requiredBytes)` で一時バッファを借用する。
  - `snapshot.CopyPixels(new Int32Rect(pixelCrop.X, pixelCrop.Y, pixelCrop.Width, pixelCrop.Height), pixels, stride, 0)` で切り抜き領域のピクセルデータのみをコピーし、`BitmapSource.Create(pixelCrop.Width, pixelCrop.Height, snapshot.DpiX, snapshot.DpiY, snapshot.Format, snapshot.Palette, pixels, stride)` で独立した `BitmapSource` を生成して `Freeze()` する。
  - `try / finally` ブロックで `ArrayPool<byte>.Shared.Return(pixels)` を確実に実行し、元スナップショットへの強参照を残さず一時バッファも即時返却する。

### 2.3 `src/NoteShot/Services/QrCodeService.cs`（編集）
- **`Bgr32` / `Bgra32` の無変換ダイレクト処理と `ArrayPool<byte>` の活用**:
  - `PixelFormats.Bgr32` および `PixelFormats.Bgra32` の画像は `FormatConvertedBitmap` による変換を行わずそのまま使用し、それぞれ `RGBLuminanceSource.BitmapFormat.BGR32` / `RGBLuminanceSource.BitmapFormat.BGRA32` として `RGBLuminanceSource` へ渡す。それ以外のピクセル形式のみ `FormatConvertedBitmap` で `PixelFormats.Bgra32` へフォールバック変換する。
  - テストから変換要否を直接検証できるよう、`internal static bool RequiresFormatConversion(PixelFormat format)` を追加する（`Bgr32` と `Bgra32` のとき `false`）。
  - ピクセルコピー先配列を毎回新規確保せず `ArrayPool<byte>.Shared.Rent(requiredBytes)` を使用し、`RGBLuminanceSource` 生成・スキャン完了後に `try / finally` で返却することで、大画像撮影時の LOH（Large Object Heap）割り当てを削減する。
- **段階的スキャンによる負荷最適化**:
  - Stage 1（通常高速スキャン）: `AutoRotate = false`, `TryHarder = false`, `TryInverted = false` の高速リーダーで即座にデコードを試行する。
  - Stage 2（反転高速スキャン）: Stage 1 で未検出かつ `luminanceSource.InversionSupported` が真の場合、`luminanceSource.invert()` に対して高速リーダーでスキャンし、ダークテーマ等の反転 QR コードを低コストで検出する。
  - Stage 3（高負荷フォールバック）: Stage 1/2 いずれも未検出の場合のみ `TryHarder = true` の高負荷リーダーを実行する。なお、`AutoRotate` は総ピクセル数が閾値以下（例: `2_500_000` px 以下、約 FHD 相当）の画像に限定し、4K／マルチモニター等の非 QR 画像における 4 方向回転スキャン負荷を抑制する。

### 2.4 `src/NoteShot/Services/CaptureCoordinator.cs`（編集）
- **`LastCaptureResult` から `LastCaptureSummary` への置き換え**:
  - フル解像度 `BitmapSource` を常時保持する `LastCaptureResult` プロパティを廃止し、代わりに `private volatile CaptureSummary? _lastCaptureSummary;` をバッキングフィールドとする `public CaptureSummary? LastCaptureSummary => _lastCaptureSummary;` を公開する。
- **撮影後処理の非同期パイプライン化**:
  - `public async Task<CaptureResult?> ExecuteCaptureAsync(CaptureMode mode, AppSettings settings, CancellationToken cancellationToken = default)` を追加する。
  - 画面撮影（`CaptureByMode`）、シャッター音再生（`_shutterSoundService?.Play()`）、前回領域記憶（`_lastRegionStore.Update`）は呼び出し元スレッドで即時実行する。
  - キャンセルされていない場合、後処理（`ProcessCapturedResult`：`Save` → `QrCodeService.Decode` → `CopyResultToClipboard` → `LastCaptureSummary` 更新 → `PruneHistoryIfConfigured` → `ShowCaptureCompleted` → `CaptureCompleted` 発火）を `Task.Run(..., cancellationToken)` 上のバックグラウンドスレッドで非同期実行し、UI スレッドをブロックしないようにする（クリップボード操作およびトースト表示は各サービスの内部で UI STA Dispatcher へ適切にマーシャリングされる）。
  - 既存の同期メソッド `ExecuteCapture(CaptureMode mode, AppSettings settings)` も共通ヘルパー `ProcessCapturedResult` を同期実行する形で互換維持する。

### 2.5 `src/NoteShot/App.xaml.cs`（編集）
- **`LastCaptureSummary` への参照更新**:
  - `public CaptureResult? LastCaptureResult` を `public CaptureSummary? LastCaptureSummary => _captureCoordinator?.LastCaptureSummary;` へ変更する。
- **非同期キャプチャ実行への切り替え**:
  - `ExecuteCaptureSafely` を `private async Task ExecuteCaptureSafelyAsync(CaptureMode mode)` へ置き換え、`await (_captureCoordinator?.ExecuteCaptureAsync(mode, CurrentSettings) ?? Task.FromResult<CaptureResult?>(null))` により非同期で撮影後処理を実行し、例外を捕捉・デバッグログ出力する。
  - ホットキー（`OnHotkeyTriggered`）、タスクトレイ（`OnCaptureRegionRequested` / `OnCaptureLastRegionRequested`）、ワークスペース（`OnWorkspaceCaptureRegionRequested`）、遅延キャプチャ（`StartDelayedCapture` / `DelayedCapture`）の各呼び出し元から `_ = ExecuteCaptureSafelyAsync(...)`（または `async` ラムダ）として呼び出し、UI スレッドの長時間ブロックを解消する。

### 2.6 `tests/NoteShot.Tests/`（編集）
- **`tests/NoteShot.Tests/OverlaySelectionCalculatorTests.cs`**:
  - `CropFromSnapshot` が `CroppedBitmap` ではない独立した `BitmapSource` を返すこと、および切り抜き後に元スナップショットへの参照を破棄して `GC.Collect` すると元スナップショット（`WeakReference`）が回収されることを検証するテストを追加する。
- **`tests/NoteShot.Tests/QrCodeServiceTests.cs`**:
  - `PixelFormats.Bgr32` の QR コード画像で `QrCodeService.RequiresFormatConversion(PixelFormats.Bgr32)` が `false` であり、正しくデコードできることを検証するテストを追加する。
  - 既存の通常 QR・日本語 QR・反転 QR・`Bgr24` フォールバック・非 QR・極小画像テストがすべて PASS することを確認する。
- **`tests/NoteShot.Tests/CaptureCoordinatorTests.cs`**:
  - `LastCaptureResult` 検証を `LastCaptureSummary` 検証へ更新し、完了後に元 `BitmapSource` への強参照が保持されず GC 回収可能（`WeakReference` で確認）であることを検証するテストを追加する。
  - `ExecuteCaptureAsync` が保存・QR 解析・履歴整理をバックグラウンドスレッド（呼び出し元スレッドとは別スレッド）で非同期実行し、`LastCaptureSummary`・クリップボード・通知・`CaptureCompleted` を正しく更新・発火することを検証するテストを追加する。

---

## 3. 検証計画
- `dotnet build`: 警告・エラー 0 でビルド成功すること。
- `dotnet test`: 既存テストおよび新規追加テストを含む全件が PASS すること。

---

## 4. バージョン・ドキュメント更新方針（PR 準備時）
- 性能・メモリ改善のため、PR 準備時に `Directory.Build.props` のバージョン 4 項目（`Version`, `InformationalVersion`, `AssemblyVersion`, `FileVersion`）を `0.9.1` → `0.9.2`（`0.9.2.0`）へパッチインクリメントする。
- `CHANGELOG.md` にエンドユーザー向けの改善項目を追記する（内部クラス名や実装詳細は記述しない）。
