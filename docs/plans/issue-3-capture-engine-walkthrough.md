# Issue #3 検証報告: 画面キャプチャエンジン（全画面・アクティブウィンドウ・自動保存＆クリップボードコピー）

## 1. 実装概要
GitHub Issue #3 に対応し、NoteShot（Phase 1）の画面キャプチャエンジン、Per-Monitor DPI V2 座標変換、自動保存、およびクリップボード自動コピー機能を実装しました（バージョン `0.4.0`）。

1. **GDI リソースの安全な即時解放（`Native/`）**
   - `SafeGdiHandles.cs` に `SafeWindowDcHandle`（`ReleaseDC`）、`SafeMemoryDcHandle`（`DeleteDC`）、`SafeGdiObjectHandle`（`DeleteObject`）を `SafeHandleZeroOrMinusOneIsInvalid` 派生クラスとして実装しました。
   - `CaptureNativeMethods.cs` に `user32.dll` / `gdi32.dll` / `dwmapi.dll` / `shcore.dll` の P/Invoke を集約しました。
   - `SelectObject` の旧 GDI オブジェクトを `try / finally` で復元し、`Imaging.CreateBitmapSourceFromHBitmap` 後に即座に `Freeze()` して `using` スコープ終了時に `HBITMAP` と `HDC` を即時破棄することで GDI ハンドルリークを防止しています。
2. **Per-Monitor DPI V2 座標系・ドメインモデル（`Models/` / `Services/`）**
   - 物理ピクセル座標の不変値オブジェクト `PixelRect`、モニター情報 `MonitorInfo`、全画面撮影範囲 `FullScreenCaptureTarget`、撮影結果 `CaptureResult` を実装し、`AppSettings` に `FullScreenTarget`（既定値 `AllMonitors`）を追加しました。
   - `DpiCoordinateService` に物理ピクセル⇔論理座標（DIP）変換、混在 DPI モニター原点基準変換、点包含・最大交差面積によるモニター検索、仮想デスクトップ境界算出、および Win32 モニター列挙を実装しました。
3. **全画面・アクティブウィンドウキャプチャ（`Services/`）**
   - `CaptureService` により、全モニターまたはカーソル所在モニターを対象とした全画面キャプチャ（`BitBlt` / `SRCCOPY | CAPTUREBLT`）と、`DWMWA_EXTENDED_FRAME_BOUNDS` を用いてドロップシャドウを除外し、最小化除外・仮想画面境界クランプおよびウィンドウタイトル取得を行うアクティブウィンドウキャプチャを実装しました。
4. **自動保存・クリップボードコピー・ホットキー連携（`Services/` / `App.xaml.cs`）**
   - `CaptureFileNameBuilder` により `{Date}_{Time}_{Title}` 展開、禁止文字・制御文字サニタイズ、Windows 予約デバイス名回避、長大タイトル切り詰め、重複時の連番付与（`_2`, `_3`, ...）を実装しました。
   - `CaptureSaveService` で保存先自動作成と PNG / JPEG（品質 1〜100）保存を、`ClipboardService` で一時競合リトライ付きのクリップボード画像コピーを実装し、`CaptureCoordinator` を通じて `App.xaml.cs` の `OnHotkeyTriggered`（`FullScreen` / `ActiveWindow`）へ接続しました。

---

## 2. 変更・新規作成ファイル一覧

| 種別 | パス | 内容 |
| :--- | :--- | :--- |
| 新規 | `src/NoteShot/Native/SafeGdiHandles.cs` | `HDC` / `HBITMAP` 用 `SafeHandle` ラッパー 3 種 |
| 新規 | `src/NoteShot/Native/CaptureNativeMethods.cs` | GDI / DWM / Shcore / User32 の P/Invoke 定義 |
| 新規 | `src/NoteShot/Models/PixelRect.cs` | 物理ピクセル矩形値オブジェクト |
| 新規 | `src/NoteShot/Models/MonitorInfo.cs` | モニター領域・DPI 情報モデル |
| 新規 | `src/NoteShot/Models/FullScreenCaptureTarget.cs` | 全画面キャプチャ対象列挙型 |
| 新規 | `src/NoteShot/Models/CaptureResult.cs` | 撮影・保存・クリップボード結果レコード |
| 編集 | `src/NoteShot/Models/AppSettings.cs` | `FullScreenTarget` プロパティと正規化処理を追加 |
| 新規 | `src/NoteShot/Services/DpiCoordinateService.cs` | DPI 座標変換・モニター検索・仮想画面境界算出 |
| 新規 | `src/NoteShot/Services/CaptureService.cs` | `ICaptureService` および全画面・アクティブウィンドウ撮影 |
| 新規 | `src/NoteShot/Services/CaptureFileNameBuilder.cs` | ファイル名テンプレート展開・サニタイズ・連番回避 |
| 新規 | `src/NoteShot/Services/CaptureSaveService.cs` | `ICaptureSaveService` および PNG / JPEG 保存処理 |
| 新規 | `src/NoteShot/Services/ClipboardService.cs` | `IClipboardService` およびリトライ付き画像コピー |
| 新規 | `src/NoteShot/Services/CaptureCoordinator.cs` | 撮影〜自動保存〜クリップボードコピーの統合制御 |
| 編集 | `src/NoteShot/App.xaml.cs` | `CaptureCoordinator` 初期化とホットキー実行接続 |
| 新規 | `tests/NoteShot.Tests/PixelRectTests.cs` | 物理矩形の生成・包含・クランプの単体テスト（8 ケース） |
| 新規 | `tests/NoteShot.Tests/DpiCoordinateServiceTests.cs` | DPI 変換・混在 DPI・モニター検索の単体テスト（13 ケース） |
| 新規 | `tests/NoteShot.Tests/CaptureFileNameBuilderTests.cs` | テンプレート展開・サニタイズ・予約名・連番の単体テスト（14 ケース） |
| 新規 | `tests/NoteShot.Tests/CaptureSaveServiceTests.cs` | PNG / JPEG 保存・品質・連番重複回避の単体テスト（2 件） |
| 新規 | `tests/NoteShot.Tests/CaptureCoordinatorTests.cs` | キャプチャ統合フロー・設定フラグの単体テスト（6 ケース） |
| 編集 | `tests/NoteShot.Tests/SettingsServiceTests.cs` | `FullScreenTarget` 既定値と保存・再読込検証を追加 |
| 編集 | `Directory.Build.props` | バージョン 4 項目を `0.4.0`（`0.4.0.0`）へ更新 |
| 編集 | `CHANGELOG.md` | `[0.4.0]` リリースノート追記 |
| 編集 | `docs/PROJECT.md` | Phase 1 のキャプチャエンジンおよび自動保存・コピー項目を `[x]` へ更新 |

---

## 3. ビルドおよびテスト検証結果

| 検証項目 | コマンド | 結果 |
| :--- | :--- | :--- |
| ビルド検証 | `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers` | 成功（警告 0、エラー 0） |
| 単体テスト | `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers` | 成功（合計 105 件: 合格 105、失敗 0、スキップ 0） |

- 内訳: 既存テスト 62 件 + 新規テスト 43 件（`PixelRectTests` 8 ケース、`DpiCoordinateServiceTests` 13 ケース、`CaptureFileNameBuilderTests` 14 ケース、`CaptureSaveServiceTests` 2 件、`CaptureCoordinatorTests` 6 ケース）
- 注記: Win32 実画面（`BitBlt` / `DwmGetWindowAttribute` / `Clipboard.SetImage`）を伴う動作は単体テストではモックおよび境界・純粋ロジックで検証しており、実環境での撮影確認は下記ポイントをご参照ください。

---

## 4. 実機・手動確認ポイント（ユーザー確認用）
- 混在 DPI のマルチモニター環境で `Shift + PrintScreen`（全画面）を押下した際、仮想デスクトップ全体がズレや欠けなく `Captures\` フォルダへ保存され、クリップボードへコピーされること。
- `Alt + PrintScreen`（アクティブウィンドウ）を押下した際、ドロップシャドウ余白を除いたウィンドウ本体のみが撮影され、ファイル名にウィンドウタイトルが含まれること。
- 同一秒内の連続撮影や同名タイトル撮影時に `_2`, `_3` の連番が付与され、既存ファイルが上書きされないこと。
- 連続撮影前後で Windows タスクマネージャーの「GDI オブジェクト」数が増加し続けないこと。
