# Issue #4 実装計画: 領域選択オーバーレイ（画面凍結・拡大ルーペ・座標/サイズ表示・ウィンドウ/UI枠自動検出）

## 1. 目的とスコープ
GitHub Issue #4 に対応し、NoteShot（Phase 1）の Screenpresso 風「画面凍結方式」による任意領域選択オーバーレイを実装する。

1. **画面凍結オーバーレイ（`CaptureOverlayWindow`）**: 起動直後に仮想デスクトップ全体の静止画スナップショットを取得し、全モニターを覆う枠なし最前面ウィンドウ（`WindowStyle="None"`, `AllowsTransparency="False"`）へ表示することで、ホバーで消えやすいメニューや動的コンテンツを正確に切り抜けるようにする。
2. **ウィンドウ／UI 要素の自動検出＆ハイライト**: マウスホバー時に `EnumWindows` / `DwmGetWindowAttribute`（`DWMWA_EXTENDED_FRAME_BOUNDS`・`DWMWA_CLOAKED`）/ `EnumChildWindows` および UI Automation（`AutomationElement.FromHandle` + 浅い `TreeWalker`）によりカーソル配下の要素矩形を自動検出し、ハイライト表示およびクリックのみでの即撮影を実現する。
3. **任意矩形ドラッグ選択・座標/サイズ HUD・拡大ルーペ**: マウスドラッグによる任意矩形選択、左上座標および幅×高さ（px）表示、カーソル周辺 `19 × 19` ピクセルの 8 倍拡大ルーペ（中心 1px ターゲット枠および中心色 HEX 表示付き）を実装する。
4. **キーボード操作と 1px 微調整**: `Esc`（およびホバー中右クリック）によるキャンセル、ドラッグ中右クリックによる再選択復帰、`Enter` / `Space` によるハイライト要素確定、矢印キーによる 1px 単位のカーソル位置・選択領域位置／サイズ（`Shift + 矢印`）微調整を実装する。
5. **混在 DPI・マルチモニター厳密対応と単体テスト**: Win32 物理ピクセル座標系と `SetWindowPos` / `GetCursorPos` を基準に、混在 DPI・負座標マルチモニター環境でもハイライト・ルーペ・切り抜き結果が 1px のズレもなく一致する設計とし、純粋ロジックおよび ViewModel の xUnit 単体テストを `tests/NoteShot.Tests` に追加する。

---

## 2. アーキテクチャ方針

### 2.1 画面凍結と混在 DPI・マルチモニター厳密配置
- **起動シーケンス（瞬間凍結）**:
  1. ホットキー（`PrintScreen` 等）またはタスクトレイメニュー「領域を選択して撮影」がトリガーされた直後、オーバーレイ表示前に仮想デスクトップ全体の物理矩形（`DpiCoordinateService.GetVirtualScreenBounds()`）の静止画スナップショットを `ICaptureService.CaptureRegion` でメモリへ取得する。
  2. 続けて `EnumWindows` / `EnumChildWindows` により可視トップレベルウィンドウおよび子ウィンドウの Z オーダー付き矩形リストを即座に収集する（オーバーレイ表示前に実行することで、オーバーレイ自身の映り込みやポップアップメニュー消失を防止する）。
  3. 枠なし最前面ウィンドウ `CaptureOverlayWindow` を即座に表示し、直後にバックグラウンドタスク（オーバーレイ終了時に自動キャンセル）で各可視トップレベルウィンドウに対し UI Automation の浅い要素走査（深さ上限 2・要素数上限および時間予算付き）を実行して候補へマージする。
- **混在 DPI 環境での 1:1 物理ピクセル一致**:
  - `PerMonitorV2` 環境では単一 HWND が複数 DPI モニターを跨いでも DWM が物理ピクセル 1:1 で合成する特性を活かし、`CaptureOverlayWindow` の `OnSourceInitialized` / `OnDpiChanged` で Win32 `SetWindowPos` を用いて仮想デスクトップ全体の物理矩形 `(X, Y, Width, Height)` へ厳密配置する（`WM_DPICHANGED` による意図しないウィンドウ縮小を防止）。
  - 背景 `<Image>` は `Stretch="Fill"` / `RenderOptions.BitmapScalingMode="NearestNeighbor"` で描画し、マウスイベント座標は Win32 `GetCursorPos` から直接物理座標を取得することで WPF 論理座標の丸め誤差を排除する。
  - すべての内部計算（選択矩形、ハイライト矩形、ルーペ抽出、最終切り抜き）を仮想スクリーン物理ピクセル（`PixelRect`）で統一し、オーバーレイ描画時のみウィンドウ実効 DPI（`VisualTreeHelper.GetDpi`）を用いてキャンバス DIP へ変換する。
  - 最終画像はオーバーレイ終了後の再撮影ではなく、凍結済みスナップショットから `CroppedBitmap` で切り抜いて `Freeze()` することで、ホバーメニューや動的コンテンツをそのまま保存する。

### 2.2 ウィンドウ／UI 要素の自動検出とヒットテスト
- **Win32 ウィンドウ列挙（`WindowRegionDetector`）**:
  - `EnumWindows`（前面から背面への Z オーダー順）でトップレベルウィンドウを走査し、非表示（`!IsWindowVisible`）、最小化（`IsIconic`）、クローク状態（`DWMWA_CLOAKED != 0`）、クリック透過レイヤードウィンドウ、サイズ 0 および自オーバーレイウィンドウを除外する。
  - 各ウィンドウの可視境界は `DWMWA_EXTENDED_FRAME_BOUNDS`（失敗時は `GetWindowRect`）で取得して仮想デスクトップ境界へクランプし、`GetWindowTextW` でウィンドウタイトルを取得する。
  - あわせて `EnumChildWindows` で可視子ウィンドウの矩形も収集する。
- **UI Automation 要素補完（非同期・安全制限付き）**:
  - `AutomationElement.FromHandle(hwnd)`（最前面オーバーレイ越しでも HWND 指定で対象アプリの UI ツリーを取得可能）と `TreeWalker.ControlViewWalker` により深さ 2 まで走査し、最小サイズ（16×16px 以上）を満たす要素を親ウィンドウ境界内へクランプして追加する。
  - 要素数上限・タイムアウト予算・例外捕捉（`ElementNotAvailableException` / `COMException` 等）を設け、UI フリーズやクラッシュを完全に防止する。
- **Z オーダー考慮のヒットテスト（純粋ロジック）**:
  - カーソル物理座標 `(x, y)` を含む最前面（最小 `ZOrder`）のトップレベルウィンドウを特定し、**そのウィンドウに属する候補のみ**から面積最小の要素を選択する（背面ウィンドウの子要素が前面ウィンドウ越しに誤検出されるのを防止）。
  - 該当トップレベルウィンドウが存在しない空き領域では、カーソル所在モニターの物理境界へフォールバックする。

### 2.3 操作性・拡大ルーペ・HUD 設計
- **ドラッグ閾値とクリック即撮影**:
  - 左ボタン押下後、移動量が閾値（4px）以内で離された場合は「クリック」と判定してハイライト中の自動検出要素を即座に確定撮影する。
  - 移動量が閾値を超えた場合は任意矩形ドラッグモードへ移行し、2 点（逆方向ドラッグ含む）を正規化して選択矩形を表示する。
- **キーボード操作および 1px 微調整**:
  - `Esc`: オーバーレイをキャンセルして閉じる。
  - 右クリック: ドラッグ中は選択を破棄してホバー状態へ復帰、ホバー中はキャンセルして閉じる。
  - `Enter` / `Space`: ホバー中のハイライト要素を確定撮影する。
  - 矢印キー（ホバー中）: カーソル位置を 1 物理ピクセル単位（`Shift + 矢印` で 10px）で微調整し、`SetCursorPos` で OS カーソルも同期する。
  - 矢印キー（ドラッグ中）: 選択矩形の位置をサイズ維持のまま 1 物理ピクセル単位で移動（仮想デスクトップ境界内クランプ）。`Shift + 矢印`: 選択矩形の幅・高さを 1 物理ピクセル単位で増減（最小 1×1、境界内クランプ）。
- **描画パフォーマンスとモニター端自動フリップ**:
  - 選択範囲外の暗幕（`#78000000`）は `CombinedGeometry` ではなく軽量な 4 枚の `<Rectangle>`（上・下・左・右）で構成し、高リフレッシュレート環境でも滑らかに追従させる。
  - 拡大ルーペは単一の再利用可能 `WriteableBitmap`（`19 × 19` BGRA32）へ `CopyPixels` + `WritePixels` で毎フレームゼロ割り当て更新し、`NearestNeighbor` で 8 倍拡大表示する（画面端では暗色パディングして中心ピクセルを常に中央 `(9, 9)` へ維持し、中心ピクセル色 `#RRGGBB` も表示）。
  - 拡大ルーペおよび座標/サイズ HUD バッジの配置は、カーソル所在モニターの境界に対してはみ出しを検出し、左右・上下へ自動フリップする純粋計算クラス（`OverlaySelectionCalculator`）で決定する。

### 2.4 サービス連携（MVVM・疎結合）
- `IRegionSelectionService` を新設し、`CaptureCoordinator` は WPF ウィンドウへ直接依存せず `CaptureMode.Region` を `IRegionSelectionService.CaptureRegionInteractive()` へ委譲する。
- オーバーレイ表示中の多重起動を防ぐ再入ガードを `RegionSelectionService` に設ける。
- `App.xaml.cs` で `CaptureMode.Region` ホットキーと `TrayIconService` の「領域を選択して撮影」メニュー項目を `CaptureCoordinator` へ接続する（トレイメニュー経由時はメニュー消去後に撮影を開始するため `DispatcherPriority.Background` で遅延起動）。

---

## 3. 変更・新規作成対象ファイル一覧

### 3.1 Native（`src/NoteShot/Native/`）
1. `src/NoteShot/Native/CaptureNativeMethods.cs`（編集）
   - `EnumWindows`, `EnumChildWindows`, `IsWindowVisible`, `GetWindowLongW`, `GetClassNameW`, `DwmGetWindowAttribute`（`int` オーバーロード / `DWMWA_CLOAKED`）, `SetWindowPos`, `SetCursorPos` および関連定数・デリゲートを追加する。

### 3.2 Models（`src/NoteShot/Models/`）
2. `src/NoteShot/Models/DetectedRegion.cs`（新規）
   - 自動検出されたウィンドウ／UI 要素の物理境界・タイトル・Z オーダー・階層深度・親ウィンドウハンドルを保持する不変レコードを定義する。
3. `src/NoteShot/Models/OverlayInteractionState.cs`（新規）
   - オーバーレイの操作状態（`Hovering`, `PendingDrag`, `Dragging`）を定義する。
4. `src/NoteShot/Models/PixelRect.cs`（編集）
   - 2 点からの正規化生成（`FromPoints`）、サイズ維持境界クランプ移動（`TranslateClamped`）、最小 1×1 境界クランプサイズ変更（`ResizeClamped`）を追加する。

### 3.3 Services（`src/NoteShot/Services/`）
5. `src/NoteShot/Services/OverlaySelectionCalculator.cs`（新規）
   - ドラッグ閾値判定、点クランプ、物理→オーバーレイ DIP 変換、拡大ルーペ／HUD バッジのモニター端自動フリップ配置計算、ルーペサンプリング範囲計算、スナップショット切り抜き（`CropFromSnapshot`）、Z オーダー＋最小面積ヒットテストの純粋ロジックを集約する。
6. `src/NoteShot/Services/WindowRegionDetector.cs`（新規）
   - `IWindowRegionDetector` インターフェースおよび `EnumWindows` / DWM / `EnumChildWindows` + 非同期浅層 UI Automation による領域検出サービスを実装する。
7. `src/NoteShot/Services/MagnifierImageBuilder.cs`（新規）
   - 凍結スナップショットから中心揃え `19 × 19` ピクセルパッチを再利用 `WriteableBitmap` へ抽出し、中心ピクセル RGB/HEX 色を返すビルダーを実装する。
8. `src/NoteShot/Services/RegionSelectionService.cs`（新規）
   - `IRegionSelectionService` インターフェースおよび、スナップショット取得→候補列挙→`CaptureOverlayWindow` モーダル表示→スナップショット切り抜き・再入防止ガードを統合するサービスを実装する。
9. `src/NoteShot/Services/CaptureCoordinator.cs`（編集）
   - オプション引数 `IRegionSelectionService?` を受け取り、`CaptureMode.Region` のディスパッチおよび自動保存・クリップボード連携を接続する。
10. `src/NoteShot/Services/TrayIconService.cs`（編集）
    - コンテキストメニューに「領域を選択して撮影」項目と `CaptureRegionRequested` イベントを追加する。

### 3.4 ViewModels（`src/NoteShot/ViewModels/`）
11. `src/NoteShot/ViewModels/CaptureOverlayViewModel.cs`（新規）
    - `ObservableObject`（`CommunityToolkit.Mvvm`）ベースのオーバーレイ状態・マウス／キーボード操作・1px 微調整・UIA 候補マージ・DIP 描画座標管理 ViewModel を実装する。

### 3.5 Views（`src/NoteShot/Views/`）
12. `src/NoteShot/Views/CaptureOverlayWindow.xaml`（新規）
    - 凍結スナップショット表示、4 枚暗幕、全画面クロスヘア、ハイライト／選択枠、座標・サイズ HUD バッジ、8 倍拡大ルーペパネル、操作ヒントバーのレイアウトを定義する。
13. `src/NoteShot/Views/CaptureOverlayWindow.xaml.cs`（新規）
    - `SetWindowPos` による仮想デスクトップ物理座標配置、`OnDpiChanged` 再適用、`GetCursorPos` / `SetCursorPos` 連携、マウス／キー入力イベントの ViewModel 委譲、UIA 非同期タスクのライフサイクル・リソース解放を実装する。

### 3.6 アプリケーション統合（`src/NoteShot/`）
14. `src/NoteShot/App.xaml.cs`（編集）
    - `WindowRegionDetector`・`RegionSelectionService` を初期化して `CaptureCoordinator` へ接続し、`OnHotkeyTriggered`（`CaptureMode.Region`）および `TrayIconService.CaptureRegionRequested` から領域選択を実行できるようにする。

### 3.7 単体テスト（`tests/NoteShot.Tests/`）
15. `tests/NoteShot.Tests/PixelRectTests.cs`（編集）
    - `FromPoints`（逆方向ドラッグ・同一点・負座標）、`TranslateClamped`、`ResizeClamped` の境界値テストを追加する。
16. `tests/NoteShot.Tests/OverlaySelectionCalculatorTests.cs`（新規）
    - ドラッグ閾値、負座標・混在 DPI でのオーバーレイ DIP 変換、ルーペ／HUD バッジのモニター端フリップ配置、Z オーダー＋前面ウィンドウ限定 UI 要素ヒットテスト、`CropFromSnapshot` の切り抜き検証を追加する。
17. `tests/NoteShot.Tests/CaptureOverlayViewModelTests.cs`（新規）
    - ホバーハイライト追従、クリック即撮影、ドラッグ矩形確定、右クリック復帰／キャンセル、`Esc` キャンセル、矢印キーによるカーソル 1px（`Shift` 10px）・位置 1px・サイズ 1px 微調整、UIA 非同期候補マージのテストを追加する。
18. `tests/NoteShot.Tests/CaptureCoordinatorTests.cs`（編集）
    - `CaptureMode.Region` の成功時（保存・コピー・`LastCaptureResult` 更新）およびキャンセル時（`null` 返却・副作用なし）のテストを追加する。

### 3.8 バージョン・ドキュメント同期（実装完了時に更新）
19. `Directory.Build.props`
    - 新機能追加に伴いバージョン 4 項目（`Version`, `InformationalVersion`, `AssemblyVersion`, `FileVersion`）を `0.4.0` → `0.5.0`（`0.5.0.0`）へ更新する。
20. `CHANGELOG.md`
    - エンドユーザー向け記述として `## [0.5.0] - 2026-12-11` セクションを追加し、最上部に空の `## [Unreleased]` を配置する。
21. `docs/PROJECT.md`
    - Phase 1 の「領域選択オーバーレイ（画面凍結、拡大ルーペ、座標/サイズ表示、ウィンドウ/UI枠自動検出）」を `[x]` へ更新する。
22. `docs/plans/issue-4-region-selection-overlay-walkthrough.md`（新規）
    - 実装・テスト検証完了後に検証報告を作成する。

---

## 4. 検証計画
1. `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers`
   - 警告 0・エラー 0 でビルドが成功すること。
2. `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers`
   - 既存テスト（105 件）および新規追加テストがすべて 100% PASS すること。
3. 実機・動作確認観点（ユーザー確認用）
   - ホバーで消えやすいメニューやツールチップ表示中に `PrintScreen` を押した際、画面が瞬時に凍結され、メニューが消えずに正確に切り抜き保存・クリップボードコピーできること。
   - 混在 DPI のマルチモニター環境（負座標モニター含む）で全モニターにオーバーレイがズレなく表示され、ハイライト枠・8 倍拡大ルーペ・切り抜き結果の位置が 1px のズレもなく一致すること。
   - ホバー時のウィンドウ／UI 要素ハイライトをクリックするだけで即撮影でき、ドラッグ時は座標・`W × H px`・拡大ルーペがモニター端で見切れずに追従すること。
   - `Esc` や右クリックでのキャンセル・再選択、および矢印キー（`Shift + 矢印` 含む）による 1px 微調整が正しく動作すること。
