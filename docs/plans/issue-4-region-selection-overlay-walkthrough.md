# Issue #4 検証報告: 領域選択オーバーレイ（画面凍結・拡大ルーペ・座標/サイズ表示・ウィンドウ/UI枠自動検出）

## 1. 実装概要
GitHub Issue #4 に対応し、NoteShot（Phase 1）の Screenpresso 風「画面凍結方式」による任意領域選択オーバーレイを実装しました（バージョン `0.5.0`）。

1. **画面凍結オーバーレイと混在 DPI 厳密配置（`Views/`・`Services/`）**
   - `RegionSelectionService` がオーバーレイ表示直前に仮想デスクトップ全体の静止画スナップショットを `ICaptureService.CaptureRegion` でメモリへ取得し、`CaptureOverlayWindow`（`WindowStyle="None"`, `AllowsTransparency="False"`）を `SetWindowPos` により仮想デスクトップ物理矩形へ厳密配置することで、ホバーで消えやすいメニューやツールチップもそのまま凍結・切り抜きできるようにしました。
   - `OnDpiChanged` でも `SetWindowPos` による物理境界の再適用と DPI スケール再計算を行い、混在 DPI・負座標マルチモニター環境でもハイライト・ルーペ・切り抜き結果（`CroppedBitmap`）が 1px のズレもなく一致するよう設計しました。
2. **ウィンドウ／UI 要素の自動検出＆ Z オーダー考慮ヒットテスト（`Services/`・`Native/`）**
   - `CaptureNativeMethods` へ `EnumWindows`, `EnumChildWindows`, `IsWindowVisible`, `GetWindowLongW`, `GetClassNameW`, `DWMWA_CLOAKED` 取得用 `DwmGetWindowAttribute`, `SetWindowPos`, `SetCursorPos` を追加しました。
   - `WindowRegionDetector` により、表示直前に可視トップレベルウィンドウ（`DWMWA_EXTENDED_FRAME_BOUNDS` 基準・クローク／最小化／クリック透過／シェルウィンドウ除外）および子ウィンドウ矩形を収集し、オーバーレイ表示後に浅層 UI Automation（`AutomationElement.FromHandle` + `TreeWalker.ControlViewWalker`、深さ 2・件数／時間予算付き）をバックグラウンド実行して候補へマージしています。
   - `OverlaySelectionCalculator.FindHitRegion` で最前面トップレベルウィンドウを先に特定し、同一ウィンドウ配下の候補のみから最小面積要素を選択することで、背面ウィンドウの要素誤検出を防止しています。
3. **任意矩形ドラッグ・8 倍拡大ルーペ・HUD・1px 微調整（`ViewModels/`・`Models/`）**
   - `PixelRect` へ `FromPoints`（2 点正規化）、`TranslateClamped`、`ResizeClamped` を追加し、`CaptureOverlayViewModel` でホバー／クリック即撮影／ドラッグ選択／右クリック復帰・キャンセル／`Esc` キャンセル／`Enter`・`Space` 確定／矢印キーによる 1px 微調整（ホバー時 1px・`Shift` 10px カーソル移動、ドラッグ時 1px 位置移動・`Shift` サイズ変更）を実装しました。
   - 選択範囲外は軽量な 4 枚暗幕（`TopScrimRect` 等）で描画し、`MagnifierImageBuilder` により再利用 `WriteableBitmap`（`19 × 19` ピクセル、アルファ補正付き・8 倍拡大・中心色 `#RRGGBB` 表示）を毎フレームゼロ割り当て更新しています。ルーペ・HUD バッジはモニター端ではみ出す場合に自動フリップします。
4. **アプリケーション連携（`App.xaml.cs`・`CaptureCoordinator`・`TrayIconService`）**
   - `CaptureCoordinator` へ `IRegionSelectionService` を接続して `CaptureMode.Region` を実行可能にし、`App.xaml.cs` のホットキーイベントおよび `TrayIconService` の新設メニュー項目「領域を選択して撮影」（メニュー閉鎖後に `DispatcherPriority.Background` で起動）から領域選択キャプチャを利用できるようにしました。
5. **低レベルキーボードフックの専用メッセージループスレッド化（2 回目以降 OS 標準動作化の修正）**
   - 初回 `PrintScreen` 押下直後に UI スレッド上で同期実行される画面凍結スナップショット取得・XAML ロード・保存処理等により Windows の低レベルフックタイムアウト（`LowLevelHooksTimeout`）を超過してフックがサイレント解除される問題を解消するため、`LowLevelKeyboardHook` を専用バックグラウンドメッセージループスレッド（`NoteShot.LowLevelKeyboardHook`）上で登録・運用するよう改修しました。
   - あわせて `CaptureOverlayWindow.StartUiAutomationScan()` が `RegionSelectionService` で収集済みのトップレベルウィンドウ一覧（`CaptureOverlayViewModel.InitialTopLevelWindows`）を再利用し、UI スレッド上での二重ウィンドウ列挙を解消しました。
6. **自動検出枠の粒度調整・タイトルバー優先・ホイール / Tab 枠階層切替**
   - 子ウィンドウおよび UI Automation 要素の検出基準を見直し、細小要素（80×80px 未満）や親ウィンドウ面積の 85% を超える全面ラッパー子要素を除外し、UI Automation は構造コンテナ種別（`Pane`, `Document`, `Group`, `List`, `Tree`, `DataGrid`, `Table`, `Tab`, `Window`）のみを採用するよう改善しました。
   - ウィンドウ上部のタイトルバー／タブ帯（40 DIP）や外周フレーム帯（12 DIP）にカーソルがある場合はウィンドウ全体を既定選択するようにし、エクスプローラー等でも確実にウィンドウ全体を狙えるようにしました。
   - ホバー中のマウスホイールまたは `Tab` / `Shift + Tab` で、カーソル配下の重複除外済み候補階層（主要ペイン ↔ ウィンドウ全体 ↔ モニター全体）を循環切り替えできるようにしました。
7. **タイトルバー除外クライアント領域の例外検出と右クリック解放消費による背面誤爆防止**
   - `OverlaySelectionCalculator.IsTitleBarExcludedClientArea` を追加し、親ウィンドウ面積の 85% を超える子領域であっても上端が `MinTitleBarExclusionPx`（16px）以上下がってタイトルバーを除外しているクライアント領域は例外的に許可するようにしました（タイトルバー込み全面ラッパーは引き続き除外）。
   - `WindowRegionDetector` にて `GetClientRect` + `ClientToScreen` により標準アプリのクライアント領域を自動収集するようにし、ウィンドウ内部ホバー時はタイトルバーを除いた領域、タイトルバー／外周ホバー時はウィンドウ全体を狙えるようにしました。
   - `CaptureOverlayWindow` の右クリックキャンセル処理を `MouseRightButtonDown` での即終了から「押下時 `CaptureMouse()` 捕捉 → `MouseRightButtonUp` 完全消費 → `Dispatcher.BeginInvoke` で `HandleRightClick()` 実行」および `ContextMenuOpening` 抑止へ変更し、デスクトップ等の背面コンテキストメニュー誤表示を防止しました。

---

## 2. 変更・新規作成ファイル一覧

| 種別 | パス | 内容 |
| :--- | :--- | :--- |
| 編集 | `src/NoteShot/Native/CaptureNativeMethods.cs` | ウィンドウ列挙・DWM クローク・クライアント領域・`SetWindowPos`・`SetCursorPos` の P/Invoke 追加 |
| 編集 | `src/NoteShot/Native/HotkeyNativeMethods.cs` | 専用フックメッセージループ用の `GetMessageW`・`PeekMessageW`・`PostThreadMessageW`・`GetCurrentThreadId` 等を追加 |
| 編集 | `src/NoteShot/Services/LowLevelKeyboardHook.cs` | 専用バックグラウンドメッセージループスレッドでのフック登録・終了制御へ改修 |
| 新規 | `src/NoteShot/Models/DetectedRegion.cs` | 自動検出ウィンドウ／UI 要素の物理矩形・Z オーダー保持レコード |
| 新規 | `src/NoteShot/Models/OverlayInteractionState.cs` | オーバーレイ操作状態列挙型（`Hovering` / `PendingDrag` / `Dragging`） |
| 編集 | `src/NoteShot/Models/PixelRect.cs` | `FromPoints`・`TranslateClamped`・`ResizeClamped` を追加 |
| 新規 | `src/NoteShot/Services/OverlaySelectionCalculator.cs` | ドラッグ閾値・DIP 変換・HUD/ルーペ自動フリップ配置・ヒットテスト・切り抜き純粋ロジック |
| 新規 | `src/NoteShot/Services/WindowRegionDetector.cs` | `IWindowRegionDetector` および Win32＋非同期浅層 UI Automation 領域検出 |
| 新規 | `src/NoteShot/Services/MagnifierImageBuilder.cs` | 19×19 再利用 `WriteableBitmap`（8 倍拡大）＋中心色 `#RRGGBB` 更新ビルダー |
| 新規 | `src/NoteShot/Services/RegionSelectionService.cs` | `IRegionSelectionService` および画面凍結〜オーバーレイ〜切り抜き統合制御（再入ガード付き） |
| 編集 | `src/NoteShot/Services/CaptureCoordinator.cs` | `CaptureMode.Region` のディスパッチ接続 |
| 編集 | `src/NoteShot/Services/TrayIconService.cs` | コンテキストメニューへ「領域を選択して撮影」項目追加 |
| 新規 | `src/NoteShot/ViewModels/CaptureOverlayViewModel.cs` | オーバーレイ操作状態・4 枚暗幕・HUD/ルーペ配置・1px 微調整 ViewModel |
| 新規 | `src/NoteShot/Views/CaptureOverlayWindow.xaml` | 画面凍結オーバーレイ・暗幕・クロスヘア・HUD・8 倍拡大ルーペ・ヒントバー UI |
| 新規 | `src/NoteShot/Views/CaptureOverlayWindow.xaml.cs` | 物理境界配置・DPI 追従・物理カーソル同期・UIA バックグラウンド走査ライフサイクル |
| 編集 | `src/NoteShot/App.xaml.cs` | `RegionSelectionService` 初期化、`CaptureMode.Region` ホットキーおよびトレイメニュー連携 |
| 編集 | `tests/NoteShot.Tests/PixelRectTests.cs` | `FromPoints`・`TranslateClamped`・`ResizeClamped` の単体テスト追加（6 ケース） |
| 新規 | `tests/NoteShot.Tests/OverlaySelectionCalculatorTests.cs` | 閾値・混在 DPI 変換・モニター端フリップ・Z オーダー／クライアント領域ヒットテスト・切り抜きの単体テスト（12 ケース） |
| 新規 | `tests/NoteShot.Tests/CaptureOverlayViewModelTests.cs` | クリック即撮影・逆ドラッグ・右クリック復帰/キャンセル・矢印 1px 微調整・UIA マージ・枠切替のテスト（6 ケース） |
| 編集 | `tests/NoteShot.Tests/CaptureCoordinatorTests.cs` | `CaptureMode.Region` 確定／キャンセル連携テスト追加（2 ケース） |
| 新規 | `tests/NoteShot.Tests/LowLevelKeyboardHookTests.cs` | 専用スレッド登録・再更新・アンインストール/再登録・破棄の単体テスト（4 ケース） |
| 編集 | `Directory.Build.props` | バージョン 4 項目を `0.5.0`（`0.5.0.0`）へ更新 |
| 編集 | `CHANGELOG.md` | `[0.5.0]` リリースノート追記 |
| 編集 | `docs/PROJECT.md` | Phase 1 の領域選択オーバーレイ項目を `[x]` へ更新 |

---

## 3. ビルドおよびテスト検証結果

| 検証項目 | コマンド | 結果 |
| :--- | :--- | :--- |
| ビルド検証 | `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers` | 成功（警告 0、エラー 0） |
| 単体テスト | `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers` | 成功（合計 135 件: 合格 135、失敗 0、スキップ 0） |

- 内訳: 既存テスト 105 件 + 新規追加テスト 30 件（`PixelRectTests` +6、`OverlaySelectionCalculatorTests` +12、`CaptureOverlayViewModelTests` +6、`CaptureCoordinatorTests` +2、`LowLevelKeyboardHookTests` +4）。
- 注記: 実際のデスクトップウィンドウ列挙・UI Automation・モーダルオーバーレイ表示（`ShowDialog` / `SetWindowPos` / `GetCursorPos`）を伴う対話動作は単体テストでは純粋ロジックおよび ViewModel 境界で検証しているため、実機での操作感は下記ポイントをご参照ください。

---

## 4. 実機・手動確認ポイント（ユーザー確認用）
- メニューやツールチップ等（ホバーで消えやすい要素）を表示した状態で `PrintScreen` またはトレイメニュー「領域を選択して撮影」を実行し、画面が瞬時に凍結されてメニューが消えずに切り抜き保存・クリップボードコピーできること。
- 混在 DPI のマルチモニター環境でオーバーレイが全モニターを隙間なく覆い、ハイライト枠・8 倍拡大ルーペの中心ターゲット・切り抜き結果の位置が 1px のズレもなく一致すること。
- ホバー中の自動検出枠をクリックするだけで即座に撮影でき、ドラッグ中は座標・サイズ HUD と拡大ルーペがモニター端で見切れずに自動反転すること。
- ドラッグ中の矢印キー（1px 移動）／`Shift + 矢印キー`（1px サイズ変更）、右クリック（ドラッグ中は再選択へ復帰、ホバー中はキャンセル）、`Esc` キャンセルが期待どおり動作すること。
