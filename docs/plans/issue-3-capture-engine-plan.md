# Issue #3 実装計画: 画面キャプチャエンジン（全画面・アクティブウィンドウ・自動保存＆クリップボードコピー）

## 1. 目的とスコープ
GitHub Issue #3 に対応し、NoteShot（Phase 1）の画面キャプチャ基盤として以下の機能を実装する。

1. **GDI リソースの安全な `SafeHandle` ラッパー**: Win32 `HDC`（ウィンドウ DC / メモリ DC）および `HBITMAP` を `SafeHandleZeroOrMinusOneIsInvalid` 派生クラスで管理し、GDI ハンドルリークをゼロに保つ。
2. **Per-Monitor DPI V2 座標変換サービス（`DpiCoordinateService`）**: Win32 物理ピクセル（`PixelRect`）と WPF 論理座標（DIP）の相互変換、モニター検索、仮想デスクトップ境界算出を実装する。
3. **全画面・アクティブウィンドウキャプチャ（`CaptureService`）**: 全モニターまたはカーソル所在モニターの全画面撮影、および `DWMWA_EXTENDED_FRAME_BOUNDS` によるドロップシャドウ除外付きのアクティブウィンドウ撮影を実装する。
4. **自動保存・命名テンプレート・重複回避（`CaptureFileNameBuilder` / `CaptureSaveService`）**: 既定 `Captures\` フォルダへの PNG / JPEG 保存、命名テンプレート（`{Date}_{Time}_{Title}`）展開、禁止文字・予約デバイス名サニタイズ、および連番による重複回避を実装する。
5. **クリップボード自動コピー＆フロー統合（`ClipboardService` / `CaptureCoordinator`）**: 撮影画像のクリップボード自動コピーと、`App.xaml.cs` のグローバルホットキーイベントからのディスパッチ接続を実装する。
6. **単体テストの追加**: `PixelRect`、座標変換、ファイル命名・サニタイズ、画像保存、およびキャプチャフロー制御に関する xUnit テストを `tests/NoteShot.Tests` に追加する。

---

## 2. アーキテクチャ方針

### 2.1 GDI リソースの安全な即時解放（`SafeHandle`）
- ウィンドウ DC（`GetDC` → `ReleaseDC`）、メモリ DC（`CreateCompatibleDC` → `DeleteDC`）、および GDI ビットマップ等のオブジェクト（`CreateCompatibleBitmap` 等 → `DeleteObject`）を、用途ごとに明確に分離した `SafeHandleZeroOrMinusOneIsInvalid` 派生クラスでラップする。
- `SelectObject` によりメモリ DC へ選択した旧 GDI オブジェクトは、`try / finally` で必ず元のオブジェクトへ復元してからハンドルを解放する。
- `Imaging.CreateBitmapSourceFromHBitmap` で WPF の `BitmapSource` を生成した直後に `Freeze()` を呼び出し、`using` スコープ終了時に `HBITMAP` を即時破棄することで GDI ハンドルリークおよびスレッド間アフィニティ問題を防止する。

### 2.2 Per-Monitor DPI V2 座標系（物理ピクセル統一）
- Win32 API（`GetSystemMetrics`, `GetMonitorInfoW`, `GetWindowRect`, `DwmGetWindowAttribute`, `BitBlt`）との境界では、`int` ベースの不変値オブジェクト `PixelRect`（物理ピクセル）で座標を統一する。
- WPF ウィンドウ配置やオーバーレイ描画時に必要となる DPI スケール計算、物理ピクセル⇔DIP 変換、点包含・最大交差面積によるモニター選択、および複数モニター結合による仮想デスクトップ境界算出を純粋ロジックとして `DpiCoordinateService` に分離し、Win32 非依存で単体テスト可能にする。

### 2.3 全画面・アクティブウィンドウキャプチャ
- **全画面キャプチャ**:
  - `AppSettings.FullScreenTarget`（`FullScreenCaptureTarget`: 既定値 `AllMonitors` / `CursorMonitor`）に従い、仮想デスクトップ全体（`SM_XVIRTUALSCREEN`〜`SM_CYVIRTUALSCREEN`）またはカーソル所在モニター（`GetCursorPos` + `MonitorFromPoint` + `GetMonitorInfoW`）の物理矩形を取得し、`BitBlt`（`SRCCOPY | CAPTUREBLT`）でキャプチャする。
- **アクティブウィンドウキャプチャ**:
  - `GetForegroundWindow` で最前面ウィンドウを取得し、最小化ウィンドウ（`IsIconic`）を除外する。
  - `DwmGetWindowAttribute`（`DWMWA_EXTENDED_FRAME_BOUNDS`）を用いて Windows 10/11 の不可視ドロップシャドウ領域を除外した可視境界を取得し、取得失敗時は `GetWindowRect` へフォールバックする。
  - 最大化ウィンドウ等で画面外へ数ピクセルはみ出す境界を仮想デスクトップ境界へクランプ（`PixelRect.Intersect`）した上で撮影する。
  - あわせて `GetWindowTextW` によりウィンドウタイトルを取得し、命名テンプレートの `{Title}` へ受け渡す。

### 2.4 自動保存・命名・クリップボードコピーの責務分離
- **`CaptureFileNameBuilder`**:
  - `{Date}`（`yyyyMMdd`）、`{Time}`（`HHmmss`）、`{Title}` のプレースホルダーを展開する。
  - ファイル名に使用できない文字（`Path.GetInvalidFileNameChars()`）や制御文字を安全な置換文字へサニタイズし、Windows 予約デバイス名（`CON`, `PRN`, `AUX`, `NUL`, `COM1`〜`COM9`, `LPT1`〜`LPT9` 等）の衝突を回避する。
  - 長すぎるタイトルを安全な長さへ切り詰め、保存先に同名ファイルが存在する場合は `_2`, `_3`, ... の連番を付与して上書きを防止する。
- **`CaptureSaveService`**:
  - `SettingsService.ResolveSaveDirectory` で解決した保存先フォルダ（既定 `Captures\`）を自動作成し、`PngBitmapEncoder` または `JpegBitmapEncoder`（品質 1〜100）で画像を保存する。
- **`ClipboardService`**:
  - `IClipboardService` 実装として WPF `Clipboard.SetImage` を実行する。他アプリケーションがクリップボードを開いている際に発生する一時的な `COMException`（`CLIPBRD_E_CANT_OPEN`）に対して短時間リトライを行い、安定性を高める。
- **`CaptureCoordinator`**:
  - `ICaptureService`・`ICaptureSaveService`・`IClipboardService` を統合し、「撮影 → 自動保存 →（設定 ON 時に）クリップボードコピー」の一連フローを制御する。
  - `App.xaml.cs` の `OnHotkeyTriggered` から `CaptureMode.FullScreen` および `CaptureMode.ActiveWindow` を呼び出す（`Region` / `LastRegion` / `DelayedCapture` は後続 Issue にて接続）。

---

## 3. 変更・新規作成対象ファイル一覧

### 3.1 Native（`src/NoteShot/Native/`）
1. `src/NoteShot/Native/SafeGdiHandles.cs`（新規）
   - `SafeWindowDcHandle`（`ReleaseDC`）、`SafeMemoryDcHandle`（`DeleteDC`）、`SafeGdiObjectHandle`（`DeleteObject`）を実装する。
2. `src/NoteShot/Native/CaptureNativeMethods.cs`（新規）
   - `user32.dll`, `gdi32.dll`, `dwmapi.dll`, `shcore.dll` の P/Invoke 定義、および `RECT`, `POINT`, `MONITORINFO` 構造体・定数を集約する。

### 3.2 Models（`src/NoteShot/Models/`）
3. `src/NoteShot/Models/PixelRect.cs`（新規）
   - `readonly record struct PixelRect(int X, int Y, int Width, int Height)` および `FromEdges`、`Intersect`、`IsEmpty` 等の座標演算を実装する。
4. `src/NoteShot/Models/MonitorInfo.cs`（新規）
   - モニターの物理境界、作業領域、DPI（X/Y）、プライマリ判定を保持するモデルを定義する。
5. `src/NoteShot/Models/FullScreenCaptureTarget.cs`（新規）
   - 全画面キャプチャ対象を表す列挙型（`AllMonitors`, `CursorMonitor`）を定義する。
6. `src/NoteShot/Models/CaptureResult.cs`（新規）
   - 撮影画像（`BitmapSource`）、撮影矩形、モード、ウィンドウタイトル、撮影日時、保存ファイルパス、クリップボードコピー成否を保持する結果を定義する。
7. `src/NoteShot/Models/AppSettings.cs`（編集）
   - `FullScreenTarget` プロパティ（既定値 `FullScreenCaptureTarget.AllMonitors`）を追加し、`Normalize()` での範囲検証に対応する。

### 3.3 Services（`src/NoteShot/Services/`）
8. `src/NoteShot/Services/DpiCoordinateService.cs`（新規）
   - 物理ピクセル⇔DIP 変換、混在 DPI モニター基準変換、モニター検索（点包含・最大交差面積）、仮想画面境界算出、および Win32 モニター列挙を実装する。
9. `src/NoteShot/Services/CaptureService.cs`（新規）
   - `ICaptureService` インターフェースおよび `CaptureRegion`, `CaptureFullScreen`, `CaptureActiveWindow` を実装する。
10. `src/NoteShot/Services/CaptureFileNameBuilder.cs`（新規）
    - テンプレート展開、禁止文字・予約デバイス名サニタイズ、タイトル長制限、連番重複回避の純粋ロジックを実装する。
11. `src/NoteShot/Services/CaptureSaveService.cs`（新規）
    - `ICaptureSaveService` インターフェースおよび PNG / JPEG エンコードとファイル保存処理を実装する。
12. `src/NoteShot/Services/ClipboardService.cs`（新規）
    - `IClipboardService` インターフェースおよびリトライ付き画像クリップボードコピー処理を実装する。
13. `src/NoteShot/Services/CaptureCoordinator.cs`（新規）
    - 撮影→自動保存→クリップボードコピーの一連の調整フローを実装する。

### 3.4 アプリケーション統合（`src/NoteShot/`）
14. `src/NoteShot/App.xaml.cs`（編集）
    - `CaptureCoordinator`（および依存サービス）を初期化し、`OnHotkeyTriggered` から `CaptureMode.FullScreen` / `CaptureMode.ActiveWindow` のディスパッチを接続する。

### 3.5 単体テスト（`tests/NoteShot.Tests/`）
15. `tests/NoteShot.Tests/PixelRectTests.cs`（新規）
    - `FromEdges`、`Intersect`、`IsEmpty`、負座標を含むマルチモニター矩形計算の境界値テスト。
16. `tests/NoteShot.Tests/DpiCoordinateServiceTests.cs`（新規）
    - 混在 DPI 環境での物理⇔DIP 変換、モニター検索（点包含・最大交差面積）、仮想デスクトップ境界算出のテスト。
17. `tests/NoteShot.Tests/CaptureFileNameBuilderTests.cs`（新規）
    - テンプレート展開、禁止文字・制御文字サニタイズ、予約デバイス名回避、長大タイトル切り詰め、連番重複回避のテスト。
18. `tests/NoteShot.Tests/CaptureSaveServiceTests.cs`（新規）
    - PNG / JPEG 形式での実ファイル保存、保存先ディレクトリ自動生成、品質設定反映、重複時連番保存のテスト。
19. `tests/NoteShot.Tests/CaptureCoordinatorTests.cs`（新規）
    - モック `ICaptureService` / `ICaptureSaveService` / `IClipboardService` を用いた撮影フロー、設定フラグ反映、撮影失敗／保存失敗時の挙動テスト。

### 3.6 バージョン・ドキュメント同期（実装完了時に更新）
20. `Directory.Build.props`
    - 新機能追加に伴いバージョン 4 項目（`Version`, `InformationalVersion`, `AssemblyVersion`, `FileVersion`）を `0.3.0` → `0.4.0`（`0.4.0.0`）へ更新する。
21. `CHANGELOG.md`
    - エンドユーザー向け記述として `## [0.4.0] - 2026-12-11` セクションを追加し、最上部に空の `## [Unreleased]` を維持する。
22. `docs/PROJECT.md`
    - Phase 1 の「画面キャプチャエンジン（全画面・アクティブウィンドウ・GDI `SafeHandle`）」および「自動保存（PNG/JPEG・命名テンプレート）およびクリップボード自動コピー」を `[x]` へ更新する。
23. `docs/plans/issue-3-capture-engine-walkthrough.md`（新規）
    - 実装・テスト検証完了後に検証報告を作成する。

---

## 4. 検証計画
1. `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers`
   - 警告 0・エラー 0 でビルドが成功すること。
2. `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers`
   - 既存テストおよび新規追加テスト（`PixelRectTests`, `DpiCoordinateServiceTests`, `CaptureFileNameBuilderTests`, `CaptureSaveServiceTests`, `CaptureCoordinatorTests`）が 100% PASS すること。
3. 実機・動作確認観点（ユーザー確認用）
   - 混在 DPI のマルチモニター環境で `Shift+PrintScreen`（全画面）を実行した際、座標ズレや欠けなく撮影・保存されること。
   - `Alt+PrintScreen`（アクティブウィンドウ）を実行した際、ドロップシャドウ領域が除外されたウィンドウ境界で撮影・保存され、ファイル名にタイトルが反映されること。
   - 同一秒内の連続撮影や同名タイトル撮影時に連番が付与され、設定に応じてクリップボードへ画像が自動コピーされること。
   - 連続撮影前後でプロセスの GDI オブジェクト数が増加し続けないこと（GDI ハンドルリークがないこと）。
