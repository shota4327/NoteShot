# Issue #7 実装計画: 応用キャプチャ機能（前回領域再撮影・遅延キャプチャ・カーソル含有・シャッター音）

## 1. 目的とスコープ
GitHub Issue #7 に対応し、NoteShot（Phase 2）の応用キャプチャ機能として以下の 4 機能、ワークスペースウィンドウのキャプチャボタン拡張、および対応する単体テストを実装する。

1. **前回と同じ領域の再撮影（既定ホットキー: `Ctrl+PrintScreen`）**:
   - 直前の撮影（領域指定・アクティブウィンドウ・全画面・前回領域再撮影・遅延キャプチャ経由）で確定した物理座標矩形（`PixelRect`）を保持し、ワンキーで同一領域を即座に再撮影する。
   - 前回領域が未設定の場合、またはモニター構成変更等により現在の仮想デスクトップ範囲と交差しない場合は、自動的に領域指定モード（`CaptureMode.Region`）へフォールバックする。
2. **遅延キャプチャ（既定ホットキー: `Ctrl+Shift+PrintScreen` ＆ ワークスペース「キャプチャ」ボタンの `▽` メニュー）**:
   - **遅延秒数は `3秒`・`5秒`・`10秒` の 3 つのみ** に統一する（初期値: `3秒`）。
   - **ワークスペースウィンドウの「キャプチャ」ボタン拡張（スプリットボタン化）**:
     - 下部「キャプチャ」ボタン内の右側に下向きの三角形（`▽`）を表示する。
     - ボタン左側（カメラアイコン＋「キャプチャ」ラベル）を押すと従来通り即座に領域指定キャプチャを開始し、右側の `▽` を押すとドロップダウンメニューから **`3秒`・`5秒`・`10秒`** を選択して遅延キャプチャを開始できるようにする。
     - ドロップダウンメニューが開いている間は、ワークスペースの自動フェードクローズを一時停止して操作性を損なわないようにする。
   - **非アクティブ・クリック透過カウントダウン UI**:
     - カウントダウン中は最前面の非アクティブ・クリック透過フローティングバッジを表示し、カウントダウン完了後にキャプチャ（既定: 領域指定による画面凍結スナップショット）を実行する。
     - 他アプリのフォーカスを奪わない設計（`WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW`）とすることで、プルダウンメニューやツールチップを閉じさせずにそのまま撮影できる体験を実現する。
     - カウントダウン完了直前にバッジを確実にクローズして画面への映り込みを防止する。カウントダウン中に再度 `DelayedCapture` ホットキーを押下した場合や他モード撮影開始時は安全にキャンセルする。
3. **マウスカーソル含有／除外の切替（初期値: OFF）**:
   - `AppSettings.IncludeMouseCursor` が `true` のとき、Win32 API（`GetCursorInfo` + `CopyIcon` + `GetIconInfo` + `DrawIconEx`）を用いて、撮影対象領域内の現在マウスカーソル（ホットスポット補正済み）をキャプチャビットマップへ合成する。
   - 全画面・アクティブウィンドウ・領域指定（画面凍結スナップショット）・前回領域再撮影・遅延キャプチャのすべての撮影モードで一貫して反映する。
   - GDI ハンドル（`HICON`, `hbmMask`, `hbmColor`）は専用の `SafeHandle`／`using` ブロックにより確実に即時解放し、ハンドルリークをゼロに保つ。
4. **撮影時シャッター音オプション（初期値: OFF）**:
   - `AppSettings.PlayShutterSound` が `true` のとき、撮影が確定したタイミングでのみ、完全オフライン・外部ファイル不要でメモリ生成した短いカメラシャッター風 WAV 音声を `System.Media.SoundPlayer` で非同期再生する（キャンセル時は再生しない）。
5. **トレイメニュー連携および単体テストの充実**:
   - タスクトレイのコンテキストメニューにも「前回と同じ領域を再撮影」および「遅延キャプチャ（3秒 / 5秒 / 10秒）」を追加し、キーボード／ワークスペース／トレイのどこからでも一貫した操作で呼び出せるようにする。
   - 遅延秒数（3/5/10）正規化、前回領域保持・フォールバック・交差クランプ、遅延カウントダウン制御・配置計算、ワークスペース遅延キャプチャ要求コマンド、カーソル合成座標計算、シャッター音 WAV 生成、および `CaptureCoordinator` 統合フローの単体テストを `tests/NoteShot.Tests` に追加する。

---

## 2. アーキテクチャ方針

### 2.1 遅延秒数仕様の 3 択統一（`AppSettings`）
- `Models/AppSettings.cs`（編集）:
  - 許可される遅延秒数を `public static readonly int[] AllowedDelaySeconds = [3, 5, 10];` として定義し、既定値 `DefaultDelaySeconds = 3` を維持する（従来の `MinDelaySeconds` / `MaxDelaySeconds` による 1〜30 秒の任意範囲は廃止する）。
  - `public static int NormalizeDelaySeconds(int value)` を追加し、`3`, `5`, `10` のいずれかならそのまま返し、それ以外の値（破損・手動編集・旧設定の任意数値等）は安全に `DefaultDelaySeconds`（`3`）へ正規化する。
  - `AppSettings.Normalize()` でも `DelaySeconds = NormalizeDelaySeconds(DelaySeconds)` を適用する。

### 2.2 ワークスペース「キャプチャ」ボタンのスプリットボタン化（`WorkspaceWindow` / `WorkspaceViewModel`）
- **`Views/WorkspaceWindow.xaml`（編集）**:
  - 下部左側の「キャプチャ」ボタンを、高さ `90 DIP`（他ボタン「フォルダを開く」「閉じる」と統一）・幅 `112 DIP`・角丸 `10` の一体型プライマリブルースプリットボタン構成へ変更する（最小ウィンドウ幅 `380 DIP` 内に余裕を持って収まる寸法）。
  - 外側 `Border`（`#FF0284C7` 背景・`#8838BDF8` 枠線）の内側を 3 列 `Grid` で分割する：
    1. **左列（`Width="*"`）**: カメラアイコン＋「キャプチャ」ラベルのメインボタン（`Command="{Binding RequestCaptureRegionCommand}"`、押下で即座に領域指定撮影を実行）。
    2. **中央列（`Width="1"`）**: ボタン内を視覚的に区切る半透明の縦セパレーター。
    3. **右列（`Width="26"`）**: 下向きの三角形（`▽`、鮮明なベクター `Path`）を表示するドロップダウントリガーボタン（ホバー／押下時に独立してハイライト、ツールチップ「遅延キャプチャの秒数を選択」）。
  - トリガーボタンクリック時にボタン直上（`PlacementMode.Top`）へダークテーマ基調のドロップダウン `ContextMenu` を表示し、以下の 3 項目のみを提示する：
    - `3秒後にキャプチャ`（`Command="{Binding RequestDelayedCaptureCommand}"`, `CommandParameter=3`）
    - `5秒後にキャプチャ`（`Command="{Binding RequestDelayedCaptureCommand}"`, `CommandParameter=5`）
    - `10秒後にキャプチャ`（`Command="{Binding RequestDelayedCaptureCommand}"`, `CommandParameter=10`）
- **`Views/WorkspaceWindow.xaml.cs`（編集）**:
  - `▽` トリガーボタンのクリックハンドラにて、対象 `ContextMenu` の `PlacementTarget` / `Placement = PlacementMode.Top` を設定して開く。
  - 当該 `ContextMenu` の `Opened` / `Closed` イベントを既存の `_isContextMenuOpen` 管理および自動フェードクローズ一時停止・再開ロジック（`PauseAutoHideAndRestoreOpacity` / `ScheduleAutoHideIfEligible`）へ接続し、秒数選択中にウィンドウが自動で閉じないよう保護する。
- **`ViewModels/WorkspaceViewModel.cs`（編集）**:
  - `public event EventHandler<int>? CaptureDelayedRequested;` を追加。
  - `[RelayCommand] public void RequestDelayedCapture(int delaySeconds)` を追加し、`AppSettings.NormalizeDelaySeconds(delaySeconds)` で正規化した秒数（`3` / `5` / `10`）をイベント通知する。

### 2.3 前回と同じ領域の再撮影（`LastCaptureRegionStore` / `CaptureCoordinator`）
- **責務分離**:
  - `Services/LastCaptureRegionStore.cs`（新規）:
    - 直近で確定した物理座標矩形（`PixelRect? LastRegion`）をスレッドセーフに保持・更新・クリアする軽量ストア。
    - `ResolveTargetRegion(PixelRect virtualScreenBounds)` にて、記憶済み矩形と現在の仮想デスクトップ矩形との交差（`Intersect`）を計算する。未設定または交差結果が空の場合は `null` を返し、`CaptureCoordinator` 側で `CaptureMode.Region` へフォールバックする。
- **撮影フロー（`CaptureCoordinator` 拡張）**:
  - `CaptureMode.Region` / `ActiveWindow` / `FullScreen` / `LastRegion` で有効な `CaptureResult`（`!Bounds.IsEmpty`）が得られた場合、`LastCaptureRegionStore.Update(result.Bounds)` を更新する。
  - `CaptureMode.LastRegion` 実行時:
    1. 現在の仮想スクリーン境界（`Func<PixelRect>? virtualScreenBoundsProvider` 経由、未指定時は `LastRegion` をそのまま採用）に対して `ResolveTargetRegion` を評価する。
    2. 有効な矩形が取得できた場合は `_captureService.CaptureRegion(targetBounds, settings.IncludeMouseCursor)` を実行し、`CaptureMode.LastRegion`・タイトル `"LastRegion"` の `CaptureResult` を生成して通常の保存・QR 解析・クリップボードコピー・通知・履歴自動整理フローへ流す。
    3. 未設定または画面外で `null` の場合は `_regionSelectionService?.CaptureRegionInteractive(settings.IncludeMouseCursor)` へフォールバックする。

### 2.4 遅延キャプチャと非アクティブ・クリック透過カウントダウン UI
- **純粋ロジック分離（テスト容易性の確保）**:
  - `Services/DelayCountdownPositionCalculator.cs`（新規）:
    - 対象モニター（カーソル所在モニター、未取得時はプライマリモニター）の作業領域右上（既定余白 24 DIP）へ、高 DPI 対応の物理ピクセル配置矩形を算出する純粋静的クラス。
  - `ViewModels/DelayCountdownViewModel.cs`（新規）:
    - `ObservableObject`（`CommunityToolkit.Mvvm`）を継承し、`TotalSeconds`、`RemainingSeconds`、`Progress`（0.0〜1.0）、`DisplayText`、`StatusText` を管理。
  - `Services/DelayCountdownController.cs`（新規）:
    - `AppSettings.NormalizeDelaySeconds(delaySeconds)` による秒数正規化（3 / 5 / 10 秒のみ許可）、開始・1 秒ティック進行・完了コールバック・キャンセル制御・多重起動ガードをタイマー抽象（`ICountdownTimer`）経由で実装し、実時間待機なしの決定的な単体テストを可能にする。
- **UI と Win32 非アクティブ／クリック透過制御**:
  - `Views/DelayCountdownWindow.xaml` / `.xaml.cs`（新規）:
    - `ToastWindow` と統一感のあるダークスレート（`#F2111827`）＋シアンアクセント（`#FF38BDF8`）のコンパクトなフローティングバッジ（幅 164 DIP 程度）。大きな残り秒数表示、進捗バー、補助ラベル（「同じキーでキャンセル」）を表示する。
    - `WindowStyle="None"`, `AllowsTransparency="True"`, `ShowInTaskbar="False"`, `Topmost="True"`, `ShowActivated="False"`, `Focusable="False"` に加え、`OnSourceInitialized` で `WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE` を設定し、`SetWindowPos(..., HWND_TOPMOST, ..., SWP_NOSIZE | SWP_NOACTIVATE)` で配置する。
    - これにより、プルダウンメニューやツールチップを開いた状態でも一切フォーカスを奪わず、マウス操作も透過する。
- **統合サービス（`Services/DelayedCaptureService.cs` 新規）**:
  - `IDelayedCaptureService : IDisposable`（`bool IsRunning`, `void StartOrCancel(int delaySeconds, Action onCompleted)`, `void Start(int delaySeconds, Action onCompleted)`, `void Cancel()`）を定義。
  - ホットキーからの再押下時は `StartOrCancel` により進行中カウントダウンをキャンセルしてウィンドウを即時クローズする。ワークスペースの `▽` メニューやトレイメニューから秒数を明示選択した場合は、進行中のものがあれば差し替えて指定秒数（3 / 5 / 10 秒）でカウントダウンを開始する。
  - カウントダウン完了時は `DelayCountdownWindow` をクローズし、ウィンドウ消去が DWM に反映された直後に `onCompleted`（`App` 経由で `ExecuteCaptureSafely(CaptureMode.Region)`）を UI スレッド上で実行する。

### 2.5 マウスカーソル合成（`GetCursorInfo` + `DrawIconEx`）
- **Win32 P/Invoke と安全なリソース管理**:
  - `Native/CaptureNativeMethods.cs`（編集）:
    - `WsExNoActivate = 0x08000000`、`CursorShowing = 0x00000001u`、`DiNormal = 0x0003u` の定数追加。
    - `NativeCursorInfo`（`CURSORINFO`）、`NativeIconInfo`（`ICONINFO`）構造体定義。
    - `GetCursorInfo`, `CopyIcon`, `DestroyIcon`, `GetIconInfo`, `DrawIconEx` の P/Invoke 追加。
  - `Native/SafeGdiHandles.cs`（編集）:
    - `SafeIconHandle`（`DestroyIcon` で安全に解放する `SafeHandleZeroOrMinusOneIsInvalid` 派生型）を追加。
    - `SafeGdiObjectHandle` に既存ハンドルを引き受けるコンストラクタ（`internal SafeGdiObjectHandle(nint existingHandle)`）を追加し、`GetIconInfo` が生成した `hbmMask` / `hbmColor` を確実に `using` で `DeleteObject` 解放できるようにする。
    - **重要**: `CURSORINFO.hCursor` は OS の共有カーソルハンドルのため直接破棄せず、`CopyIcon` で複製した `SafeIconHandle` に対してのみ `GetIconInfo` / `DrawIconEx` / `DestroyIcon` を実行する。
- **純粋座標計算と描画責務分離**:
  - `Services/CursorOverlayRenderer.cs`（新規）:
    - 純粋静的メソッド `TryCalculateDrawPosition(PixelRect captureRegion, int cursorScreenX, int cursorScreenY, int hotspotX, int hotspotY, out int drawX, out int drawY)` により、負座標を含むマルチモニター環境およびホットスポットオフセットを考慮した描画座標と可視範囲判定を計算（単体テスト対象）。
    - `DrawCursorIfVisible(SafeMemoryDcHandle memoryDc, PixelRect captureRegion)` により、`GetCursorInfo` でカーソル表示中（`CURSOR_SHOWING`）を確認した場合にのみ `DrawIconEx` でメモリ DC へカーソルを描画する。
- **既存キャプチャサービスへの組み込み**:
  - `ICaptureService` / `CaptureService` の `CaptureRegion`, `CaptureFullScreen`, `CaptureActiveWindow` にデフォルト引数 `bool includeMouseCursor = false` を追加（既存呼び出し・テストとの互換性維持）。
  - `CopyScreenToBitmap` 内で `BitBlt` 完了後、`includeMouseCursor == true` のとき `CursorOverlayRenderer.DrawCursorIfVisible(memoryDc, region)` を呼び出す。
  - `IRegionSelectionService` / `RegionSelectionService` の `CaptureRegionInteractive(bool includeMouseCursor = false)` にデフォルト引数を追加し、凍結スナップショット取得時に `includeMouseCursor` を伝搬する。

### 2.6 シャッター音オプション（`ShutterSoundService` / `ShutterSoundWaveGenerator`）
- **`Services/ShutterSoundWaveGenerator.cs`（新規）**:
  - 外部ファイル不要・完全オフラインで 44.1kHz / 16bit モノラル PCM 形式の短いメカニカルシャッター風 WAV データ（約 80ms、2 段の微小クリック＋高速指数減衰エンベロープ、音量控えめでクリッピング無し）を生成する純粋クラス。
- **`Services/ShutterSoundService.cs`（新規）**:
  - `IShutterSoundService`（`void Play()`）を定義。
  - 生成済み WAV バイト列をキャッシュし、再生要求時に `MemoryStream` + `System.Media.SoundPlayer.Play()` で非同期再生する（オーディオデバイス不在環境等での例外は安全に吸収し、キャプチャ処理を阻害しない）。
- **`CaptureCoordinator` への統合**:
  - コンストラクタにオプション引数 `IShutterSoundService? shutterSoundService = null` を追加。
  - キャプチャ結果が確定（`captured is not null`）し、かつ `settings.PlayShutterSound == true` のときに `_shutterSoundService?.Play()` を呼び出す。

### 2.7 アプリケーション統合（`App.xaml.cs` / `TrayIconService.cs`）
- **`App.xaml.cs`（編集）**:
  - `LastCaptureRegionStore`、`ShutterSoundService`、`DelayedCaptureService` を初期化し、`CaptureCoordinator` へ注入する。
  - `OnHotkeyTriggered`:
    - `CaptureMode.LastRegion`: 実行中の遅延カウントダウンがあればキャンセルし、`ExecuteCaptureSafely(CaptureMode.LastRegion)` を実行。
    - `CaptureMode.DelayedCapture`: `CurrentSettings.DelaySeconds`（3 / 5 / 10 秒）で遅延カウントダウンを開始またはキャンセル（トグル）する。完了時に `ExecuteCaptureSafely(CaptureMode.Region)` を実行。
    - `CaptureMode.Region` / `ActiveWindow` / `FullScreen`: 実行中の遅延カウントダウンがあればキャンセルした上で即時撮影を実行。
  - `OnWorkspaceCaptureDelayedRequested(object? sender, int delaySeconds)`:
    - ワークスペースウィンドウが表示中であれば `Hide()` し、`DispatcherPriority.Background` で選択秒数（3 / 5 / 10 秒）の遅延キャプチャを開始する。
  - `OnExit`: `_delayedCaptureService?.Dispose()` および追加したトレイ・ワークスペースイベントの購読解除を漏れなく実施。
- **`TrayIconService.cs`（編集）**:
  - コンテキストメニューに「前回と同じ領域を再撮影」および「遅延キャプチャ」サブメニュー（`3秒後にキャプチャ` / `5秒後にキャプチャ` / `10秒後にキャプチャ`）を追加し、`CaptureLastRegionRequested` / `CaptureDelayedRequested`（`EventHandler<int>`）イベントを公開（`Dispose` 時に全項目のイベント購読解除・破棄を徹底）。

---

## 3. 変更・新規作成対象ファイル一覧

### 3.1 Models（`src/NoteShot/Models/`）
1. `src/NoteShot/Models/AppSettings.cs`（編集）
   - `AllowedDelaySeconds = [3, 5, 10]` および `NormalizeDelaySeconds(int value)` を追加し、`DelaySeconds` を 3・5・10 秒のみに正規化。

### 3.2 Native（`src/NoteShot/Native/`）
2. `src/NoteShot/Native/CaptureNativeMethods.cs`（編集）
   - `WsExNoActivate`, `CursorShowing`, `DiNormal`, `NativeCursorInfo`, `NativeIconInfo`, `GetCursorInfo`, `CopyIcon`, `DestroyIcon`, `GetIconInfo`, `DrawIconEx` を追加。
3. `src/NoteShot/Native/SafeGdiHandles.cs`（編集）
   - `SafeIconHandle` を追加し、`SafeGdiObjectHandle` に既存ハンドル受け取りコンストラクタを追加。

### 3.3 Services（`src/NoteShot/Services/`）
4. `src/NoteShot/Services/LastCaptureRegionStore.cs`（新規）
   - 前回撮影矩形の保持・更新・クリアおよび仮想デスクトップ境界との交差解決ロジック。
5. `src/NoteShot/Services/CursorOverlayRenderer.cs`（新規）
   - カーソル描画座標計算（純粋ロジック）および `GetCursorInfo` + `DrawIconEx` による GDI 合成処理。
6. `src/NoteShot/Services/DelayCountdownPositionCalculator.cs`（新規）
   - 遅延カウントダウンウィンドウのモニター作業領域右上配置計算（高 DPI 対応）。
7. `src/NoteShot/Services/DelayCountdownController.cs`（新規）
   - `ICountdownTimer` 抽象、`AppSettings.NormalizeDelaySeconds` による 3/5/10 秒正規化、カウントダウン進行・完了・キャンセル制御ロジック。
8. `src/NoteShot/Services/DelayedCaptureService.cs`（新規）
   - `IDelayedCaptureService` および `DelayCountdownWindow` 表示・完了後撮影トリガー・キャンセル管理。
9. `src/NoteShot/Services/ShutterSoundWaveGenerator.cs`（新規）
   - カメラシャッター風 PCM WAV バイナリ生成（純粋ロジック）。
10. `src/NoteShot/Services/ShutterSoundService.cs`（新規）
    - `IShutterSoundService` および `SoundPlayer` による非同期再生・例外保護。
11. `src/NoteShot/Services/CaptureService.cs`（編集）
    - `includeMouseCursor` オプション引数対応と `CursorOverlayRenderer` 呼び出し追加。
12. `src/NoteShot/Services/RegionSelectionService.cs`（編集）
    - `includeMouseCursor` オプション引数対応とスナップショット取得への伝搬。
13. `src/NoteShot/Services/CaptureCoordinator.cs`（編集）
    - `CaptureMode.LastRegion` 実行（未設定・画面外時は `Region` へフォールバック）、前回領域の自動更新、`includeMouseCursor` 伝搬、`PlayShutterSound` 再生連携を追加。
14. `src/NoteShot/Services/TrayIconService.cs`（編集）
    - 「前回と同じ領域を再撮影」および「遅延キャプチャ（3秒 / 5秒 / 10秒）」サブメニューとイベントを追加。

### 3.4 ViewModels & Views（`src/NoteShot/ViewModels/`, `src/NoteShot/Views/`）
15. `src/NoteShot/ViewModels/DelayCountdownViewModel.cs`（新規）
    - カウントダウン残り秒数・進捗率・表示テキスト管理 ViewModel。
16. `src/NoteShot/Views/DelayCountdownWindow.xaml`（新規）
    - ダークスレート・シアン基調のコンパクトなカウントダウンバッジ UI。
17. `src/NoteShot/Views/DelayCountdownWindow.xaml.cs`（新規）
    - 非アクティブ・クリック透過（`WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW`）および高 DPI 配置・リソース解放処理。
18. `src/NoteShot/ViewModels/WorkspaceViewModel.cs`（編集）
    - `CaptureDelayedRequested` イベントと `RequestDelayedCaptureCommand(int delaySeconds)`（3/5/10 秒正規化）を追加。
19. `src/NoteShot/Views/WorkspaceWindow.xaml`（編集）
    - 下部「キャプチャ」ボタンを、右側 `▽` ドロップダウントリガー付きスプリットボタン（3秒・5秒・10秒選択メニュー付き）へ更新。
20. `src/NoteShot/Views/WorkspaceWindow.xaml.cs`（編集）
    - `▽` ドロップダウン開閉ハンドラおよび開表示中の自動フェードクローズ一時停止・再開連携を追加。

### 3.5 エントリポイント（`src/NoteShot/`）
21. `src/NoteShot/App.xaml.cs`（編集）
    - 新規サービスの初期化・破棄、`LastRegion` / `DelayedCapture` ホットキー、ワークスペース遅延キャプチャ要求、トレイメニューのディスパッチ接続。

### 3.6 単体テスト（`tests/NoteShot.Tests/`）
22. `tests/NoteShot.Tests/SettingsServiceTests.cs`（編集）
    - `DelaySeconds` が `3`, `5`, `10` のみ保持され、それ以外の不正値（0, 1, 4, 7, 30, 99 等）が既定値 `3` へ正規化されることを検証。
23. `tests/NoteShot.Tests/WorkspaceViewModelTests.cs`（編集）
    - `RequestDelayedCapture` が 3 / 5 / 10 秒および不正値（3 秒へ正規化）で `CaptureDelayedRequested` を通知することを検証。
24. `tests/NoteShot.Tests/LastCaptureRegionStoreTests.cs`（新規）
    - 未設定時・更新・上書き・クリア・仮想画面交差クランプ・完全に画面外時の `null` 返却を検証。
25. `tests/NoteShot.Tests/DelayCountdownControllerTests.cs`（新規）
    - 3 / 5 / 10 秒のカウントダウン進行・進捗率・0 到達時完了コールバック・非許可秒数の 3 秒正規化・途中キャンセル・多重開始制御を検証。
26. `tests/NoteShot.Tests/DelayCountdownPositionCalculatorTests.cs`（新規）
    - 100% / 150% DPI・負座標サブモニター・タスクバー除外作業領域における右上配置座標を検証。
27. `tests/NoteShot.Tests/CursorOverlayRendererTests.cs`（新規）
    - ホットスポット補正・負座標マルチモニター・キャプチャ範囲内／範囲外判定の純粋計算を検証。
28. `tests/NoteShot.Tests/ShutterSoundWaveGeneratorTests.cs`（新規）
    - 生成 WAV の RIFF/WAVE/fmt/data ヘッダー構造、チャンクサイズ整合性、サンプル長・非無音性を検証。
29. `tests/NoteShot.Tests/CaptureCoordinatorTests.cs`（編集）
    - `LastRegion` の正常再撮影（前回矩形の再利用）、未設定時・画面外時の `Region` フォールバック、`IncludeMouseCursor` の各モード伝搬、`PlayShutterSound` ON/OFF およびキャンセル時非再生を検証。

### 3.7 ドキュメント・バージョン管理（実装完了時に同期更新）
30. `docs/PROJECT.md`（編集）: Phase 2 の 3 項目を `[x]` に更新。
31. `docs/basic_design.md`（編集）: 遅延キャプチャの 3/5/10 秒限定仕様・ワークスペース下部キャプチャボタン右側の `▽` メニュー・キャンセル仕様・シャッター音・前回領域フォールバック挙動を同期。
32. `Directory.Build.props`（編集）: `0.7.0` → `0.8.0`（4 項目すべて同期更新）。
33. `CHANGELOG.md`（編集）: エンドユーザー向け記述で `## [0.8.0]` セクションを確定し、最上部に空の `## [Unreleased]` を配置。
34. `docs/plans/issue-7-advanced-capture-walkthrough.md`（新規）: 実装完了後に検証結果を記録。

---

## 4. 検証計画・完了条件
1. `dotnet test NoteShot.sln` が全単体テスト 100% PASS すること（既存テスト＋新規テスト）。
2. `dotnet build NoteShot.sln` が警告 0・エラー 0 で成功すること。
3. 実動作上の品質確認観点:
   - ワークスペースウィンドウ下部「キャプチャ」ボタンの左側を押すと即時領域撮影、ボタン内右側の `▽` を押すと「3秒後にキャプチャ」「5秒後にキャプチャ」「10秒後にキャプチャ」の 3 択メニューが開き（表示中はウィンドウが自動で閉じない）、選択した秒数で遅延キャプチャが開始されること。
   - 遅延キャプチャの許可秒数が 3 秒・5 秒・10 秒のみに統一されていること。
   - `Ctrl+PrintScreen` で前回確定した物理座標矩形と完全一致する座標・サイズで繰り返し再撮影でき、未設定時は領域選択へフォールバックすること。
   - `Ctrl+Shift+PrintScreen` または `▽` メニューからの遅延キャプチャで、非アクティブ・クリック透過のカウントダウン後に画面凍結撮影が開始され、プルダウンメニューやツールチップを消さずに撮影できること（カウントダウン UI 自身が映り込まないこと）。
   - `IncludeMouseCursor = true` のときにマウスカーソルがホットスポットずれなく合成され、`false` のときは含まれないこと。
   - `PlayShutterSound = true` のときに撮影確定時のみシャッター音が再生され、`false` やキャンセル時は鳴らないこと。
