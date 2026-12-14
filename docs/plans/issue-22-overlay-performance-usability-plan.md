# Issue #22 実装計画: 領域選択オーバーレイの描画負荷軽減と操作性向上（ルーペ軽量化・選択枠平行移動）

## 1. 目的とスコープ
GitHub Issue #22 に対応し、高ポーリングレートマウス環境での描画負荷を軽減するとともに、日常の撮影体験を高める操作性改善を実装する。なお、ユーザー方針に基づき、領域選択オーバーレイ中のカラーコード（`#RRGGBB`）表示および色コードコピー機能は廃止する。

- `CaptureOverlayWindow` の高頻度 `MouseMove` に対するルーペ更新・ヒットテストを `CompositionTarget.Rendering` に基づくフレーム単位で間引く（アイドル時はイベント購読を解除し不要なフレーム駆動を発生させない）。
- ルーペのカラープレビューおよびカラーコード（`CenterPixelHex`）表示を廃止し、毎フレーム発生していた `SolidColorBrush` 生成・文字列フォーマットの負荷を完全に解消しつつ、ルーペパネルを座標表示のみのすっきりした構成へ整理する。
- 任意矩形のドラッグ選択中に `Space` キー押下で選択枠のサイズを保ったまま平行移動でき、仮想デスクトップ境界内に安全にクランプされる機能を追加する。
- 操作ヒントバー（`HintBar`）および設計ドキュメントへ新操作を反映し、関連単体テストを `tests/NoteShot.Tests` に追加する。

---

## 2. 設計・変更対象ファイル

### 2.1 `src/NoteShot/Services/OverlayPointerCoalescer.cs`（新規作成）
- **高頻度 `MouseMove` 座標のフレーム単位コアレス（間引き）ロジックの分離**:
  - `CaptureOverlayWindow` から純粋状態管理を切り出し、単体テスト可能かつゼロ割り当てで動作させる。
  - `bool Enqueue(int physicalX, int physicalY, int currentX, int currentY)`:
    - 未保留かつ現在座標と同一の場合は `false`（フレーム予約不要）。
    - 最新座標を保持し、未保留から保留状態へ遷移した初回のみ `true`（`CompositionTarget.Rendering` 購読開始）を返す。
  - `bool TryConsume(int currentX, int currentY, out int physicalX, out int physicalY)`:
    - 保留状態を解除し、現在座標と異なる場合のみ `true` と最新座標を返す（同一フレーム内で元の座標へ戻った場合の無駄更新を回避）。
  - `void Clear()`: 保留状態を破棄する。

### 2.2 `src/NoteShot/Services/MagnifierImageBuilder.cs`（編集）
- **色コード文字列生成の廃止（完全ゼロ割り当て更新）**:
  - `Update(int cursorPhysicalX, int cursorPhysicalY)` の戻り値を `void` に変更し、`ReadCenterPixelHex()` を削除する。
  - `WriteableBitmap` のピクセル転送のみを行い、毎フレームの色文字列生成を完全に無くす。

### 2.3 `src/NoteShot/ViewModels/CaptureOverlayViewModel.cs`（編集）
- **カラーコード関連プロパティの削除とルーペ高さ調整**:
  - `_centerPixelHex`、`CenterPixelHex`、`UpdateCenterPixelHex(string)` を削除する。
  - ルーペ下部の色コード行削除に合わせて `LoupePanelHeightDip` を `204.0` → `190.0` に更新する。
  - ヒントバー文言更新に合わせて `DefaultHintBarWidthDip` を `720.0` に調整する。
- **ドラッグ中の `Space` キーによる選択枠平行移動**:
  - `public bool IsPanningSelection` プロパティを追加する（`Dragging` かつ `Space` 押下中のみ `true`）。
  - `public bool BeginSelectionPan()`: `State == OverlayInteractionState.Dragging && !SelectionRect.IsEmpty` の場合に `IsPanningSelection = true` として `RecalculateVisuals()` を呼ぶ（キーリピートに対し冪等）。
  - `public void EndSelectionPan()`: `IsPanningSelection` が `true` の場合に `false` へ戻し、`RecalculateVisuals()` を呼ぶ。
  - `UpdatePointerPosition(int physicalX, int physicalY)`:
    - 移動前座標 `(previousX, previousY)` を記録し、`State == OverlayInteractionState.Dragging` かつ `IsPanningSelection` が `true` の場合は `SelectionRect.TranslateClamped(cx - previousX, cy - previousY, VirtualScreenBounds)` を適用する。
    - 実際に移動した差分 `(appliedDx, appliedDy)` を `_dragStartX`, `_dragStartY` にも加算し、全 4 方向のドラッグ（逆方向ドラッグ含む）において `Space` 解放後のリサイズ再開時に枠がジャンプしないようにする。
  - `CompletePointerRelease(int physicalX, int physicalY)`:
    - 平行移動中（`IsPanningSelection == true`）に左ボタンが離された場合は `FromPoints` ではなく `TranslateClamped` で最終差分を適用し、`IsPanningSelection = false` にして `SelectionRect` を確定する。
  - `HandleRightClick()` および `Cancel()` で確実に `IsPanningSelection = false` にリセットする。
  - `HudTitle` は平行移動中に `"任意範囲 (移動中)"`、通常ドラッグ中は `"任意範囲"` を表示する。

### 2.4 `src/NoteShot/Views/CaptureOverlayWindow.xaml`（編集）
- **ルーペのカラープレビュー・カラーコード表示の廃止**:
  - `LoupePanel` 内のカラープレビュー `<Border Background="{Binding CenterPixelHex}" />` および `<TextBlock Text="{Binding CenterPixelHex}" />` を削除し、座標表示（`LoupeCoordinatesText`）のみを中央揃えで配置する。
  - `LoupePanel` の `Height` を `204` → `190` へ調整する（`CaptureOverlayViewModel.LoupePanelHeightDip` と一致させる）。
- **選択枠平行移動中の枠色フィードバック**:
  - 選択枠 `<Border>` の `Style.Triggers` に `IsPanningSelection == True` 時の枠色トリガー（`#FFF59E0B`）を追加し、移動中とサイズ変更中を視覚的に判別しやすくする。
- **操作ヒントバー（`HintBar`）の更新**:
  - ドラッグ中の平行移動操作を追記する。
    - `クリック: 要素を即撮影  |  ホイール / Tab: 枠切替  |  ドラッグ: 範囲指定 (Space: 移動)  |  矢印: 1px微調整 (Shift: サイズ)  |  右クリック / Esc: キャンセル`

### 2.5 `src/NoteShot/Views/CaptureOverlayWindow.xaml.cs`（編集）
- **フレーム単位の `MouseMove` 間引き（`CompositionTarget.Rendering`）**:
  - `OverlayPointerCoalescer` を保持し、`OnOverlayMouseMove` では最新物理座標を `Enqueue` し、初回保留時のみ `CompositionTarget.Rendering` を購読する。
  - `OnCompositionTargetRendering` で購読を即座に解除してから保留座標を消費・適用する（マウス静止時の常時レンダリング駆動を防止）。
  - クリック押下・解放、ホイール、キー押下／解放（`Space`・`Enter`・`Tab`・矢印キー）直前に `FlushPendingPointerMove()`（左ボタン押下・解放時は最新座標の即時同期または保留クリア）を実行し、フレーム待機による操作ズレを完全に防止する。
- **ルーペ更新の簡素化**:
  - `UpdateCenterPixelHex` 呼び出しを削除し、`_magnifierBuilder.Update(...)` のみを呼び出す。
- **`Space` キーによる平行移動の押下・解放制御**:
  - `OnOverlayKeyDown` の `Key.Space` は `FlushPendingPointerMove()` 後に分岐する:
    - `_viewModel.IsDragging` 時は `_viewModel.BeginSelectionPan()` を実行する（確定させない）。
    - `_viewModel.State == OverlayInteractionState.Hovering && !e.IsRepeat` 時のみ従来の `_viewModel.ConfirmCurrentHighlight()` を実行する。
    - `PendingDrag` 中は誤確定を防ぐため無視する。
  - `KeyUp`（`OnOverlayKeyUp`）で `Key.Space` 解放時に `FlushPendingPointerMove()` → `_viewModel.EndSelectionPan()` を実行する。
  - `Deactivated`（`OnWindowDeactivated`）でも `_viewModel.EndSelectionPan()` を呼び、フォーカス喪失による状態固着を防止する。
- **イベント購読の確実な解除**:
  - `OnWindowClosed` で `CompositionTarget.Rendering`、`KeyUp`、`Deactivated` を漏れなく解除する。
- **メソッド分割**:
  - 各メソッドが 30〜50 行以内となるようキー処理・フレーム更新ヘルパーを適切に分割する。

### 2.6 ドキュメント更新（実装完了時に同期）
- `docs/basic_design.md`: 2.1 節「領域選択オーバーレイ」の操作性・描画負荷対策へ、ドラッグ中の `Space` キー平行移動およびフレーム単位の軽量描画を追記する。
- `README.md`: 「任意領域指定」の説明へ選択枠の平行移動操作を簡潔に追記する。
- `docs/PROJECT.md`: 領域選択オーバーレイ項目の説明を最新化する。

### 2.7 単体テスト（`tests/NoteShot.Tests/`）
- **`tests/NoteShot.Tests/OverlayPointerCoalescerTests.cs`（新規作成）**:
  - 同一座標移動でフレーム予約されないこと。
  - 連続した高頻度移動が 1 回のフレーム消費へ集約され最新座標のみ返ること。
  - 同一フレーム内で元座標へ戻った場合に不要な更新がスキップされること。
  - `Clear()` で保留座標が破棄されること。
- **`tests/NoteShot.Tests/MagnifierImageBuilderTests.cs`（新規作成）**:
  - 指定物理座標を中心に `WriteableBitmap` へ正しくサンプリングされること（`Bgr32` のアルファ `0xFF` 補正含む）。
  - 画面端・負座標仮想デスクトップで例外なくサンプリングされ、範囲外領域にパディング色（`#1A1A1A`）が適用されること。
- **`tests/NoteShot.Tests/CaptureOverlayViewModelTests.cs`（編集）**:
  - ドラッグ中の `BeginSelectionPan` / `EndSelectionPan` によるサイズ維持平行移動（通常ドラッグ・逆方向ドラッグ両方）。
  - 仮想デスクトップ境界（負座標含む）への安全なクランプでサイズが変わらないこと。
  - `Space` 解放後のリサイズ継続、平行移動中の左ボタン解放確定、`Hovering` / `PendingDrag` 中の `BeginSelectionPan` 無視、右クリック／キャンセル時の状態リセット、`HudTitle` 変化の検証。

---

## 3. 検証計画
1. `dotnet build NoteShot.sln --no-restore`（必要に応じて初回のみ `dotnet restore NoteShot.sln`）:
   - 警告 0・エラー 0 でビルド成功すること。
2. `dotnet test NoteShot.sln --no-restore --no-build`:
   - 既存テストおよび新規追加テストがすべて 100% PASS すること。

---

## 4. バージョン・CHANGELOG 更新方針（PR 準備時）
- 描画負荷軽減に加え、エンドユーザー向けの操作性改善（ドラッグ中の `Space` キーによる選択枠平行移動・ルーペ表示のシンプル化）を含むため、PR 準備時に `Directory.Build.props` のバージョン 4 項目（`Version`, `InformationalVersion`, `AssemblyVersion`, `FileVersion`）を `0.9.3` → `0.10.0`（`0.10.0.0`）へマイナーインクリメントする。
- `CHANGELOG.md` にはエンドユーザー向けの分かりやすい文言で `## [0.10.0] - YYYY-MM-DD` セクションを追加し、最上部に空の `## [Unreleased]` を配置する（内部クラス名やファイル名等の開発者向け詳細は記載しない）。
