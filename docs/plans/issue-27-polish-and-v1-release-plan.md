# Issue #27 実装計画: v1.0.0 リリースに向けた微調整・UI 磨き込み・PC 別設定対応

## 1. 目的とスコープ
GitHub Issue #27 の全 8 項目を実装し、NoteShot の初回正式版となる **v1.0.0** リリースに向けて UI・操作性・共有ドライブ環境での運用性を仕上げる。

### 対応項目一覧（Issue #27）
1. **ワークスペースウィンドウの位置記憶廃止・右下固定配置・移動無効化**: 位置の記憶を廃止し、表示のたびに作業領域右下の初期位置へ配置する。ドラッグによるウィンドウ移動も行わない。
2. **共有ドライブ前提での PC 別設定ファイル化**: 複数 PC から共有ドライブ上の同一フォルダを実行しても設定が競合しないよう、PC ごとに個別の設定ファイル（`settings.<PC名>.json`）を読み書きする。
3. **QR コード読み取り ON/OFF 専用ボタンの追加**: ワークスペース下部「設定」ボタンのすぐ左に、QR コード自動読み取りをワンクリックで切り替えられる専用トグルボタンを追加する。
4. **領域選択中の拡大ルーペの画面右下固定表示（接近時は左下へ退避）**: カーソル追従を止め、対象モニターの右下へ固定表示し、カーソルが右下付近へ近づいた場合のみ左下へ移動させる。
5. **キャプチャボタンおよび遅延キャプチャ `▽` ホバー時の角丸崩れ修正**: 分割ボタンのホバー／押下時に背景色が外枠の角丸からはみ出して角張って見える WPF のクリッピング不具合を修正する。
6. **スクロールバーのモダン UI 化**: 標準の Windows スクロールバーを廃止し、アプリ全体（ワークスペース・設定画面）で統一されたスリムなダークテーマ調モダン・スクロールバーを適用する。
7. **遅延時間選択プルダウンのモダン UI 化**: キャプチャボタンの遅延時間選択メニュー（および統一感のためサムネイル右クリックメニュー）をダークテーマ調和のモダンなポップアップデザインへ刷新する。
8. **設定画面内でのバージョン番号表示項目の追加**: 設定画面内で NoteShot のバージョン番号（`v1.0.0`）および使用中の設定ファイル名を確認できるようにする。

### v1.0.0 リリース対応
- ユーザーからの明示指示に基づき、`Directory.Build.props` のバージョン 4 項目を `0.12.0` → **`1.0.0`**（`1.0.0.0`）へ更新する。
- `CHANGELOG.md` に `## [1.0.0] - 2026-12-15` セクションをエンドユーザー向け表現で確定し、最上部に空の `## [Unreleased]` を維持する。
- 関連ドキュメント（`docs/basic_design.md`, `README.md`, `docs/PROJECT.md`）を最新仕様へ同期する。

---

## 2. 設計・変更対象ファイル

### 2.1 ワークスペースの右下固定配置・位置記憶廃止・移動無効化
- **`src/NoteShot/Models/AppSettings.cs`（編集）**:
  - `WorkspaceWindowBounds` プロパティおよび `Clone()` / `Normalize()` 内の参照を削除する（既存の古い設定 JSON に `WorkspaceWindowBounds` キーが残っていても `System.Text.Json` は既定で安全に無視するため後方互換性を維持）。
- **`src/NoteShot/Models/WorkspaceWindowBounds.cs`（編集）**:
  - 下部アクションボタン 5 個（キャプチャ・フォルダ・QR読取・設定・閉じる）が重ならない最小幅として `MinWidth` を `480.0` → `580.0` に更新する（既定サイズ `680 × 460 DIP` は維持）。
- **`src/NoteShot/Services/WorkspaceWindowBoundsCalculator.cs`（編集）**:
  - 記憶矩形の復元・交差探索ロジックを整理し、常に作業領域右下（余白 `20 DIP`）へ既定サイズ（狭い画面では作業領域内へクランプ）で配置する純粋メソッド `CalculateBottomRightPlacement(IReadOnlyList<MonitorInfo> monitors, MonitorInfo? preferredMonitor = null)` へ簡素化する。
- **`src/NoteShot/Views/WorkspaceWindow.xaml`（編集）**:
  - `MinWidth="580"` に更新する。
  - `WindowSurfaceBorder` の `MouseLeftButtonDown="OnSurfaceMouseLeftButtonDown"` を削除し、余白ドラッグによるウィンドウ移動を無効化する。
  - 8 方向の透明リサイズ `Thumb` および `InvisibleResizeThumbStyle` を削除し、位置・サイズともに常に初期状態の右下固定パネルとする（上辺・左辺リサイズによる位置移動を防ぎ、「常に右下初期位置・移動しない」仕様と一貫させる）。
- **`src/NoteShot/Views/WorkspaceWindow.xaml.cs`（編集）**:
  - `_savedBoundsAccessor`, `_boundsSaver`, `_hasInitializedBounds`, `PersistCurrentBounds()`, `OnSurfaceMouseLeftButtonDown()`, `IsInteractiveSurfaceElement()`, リサイズ関連ハンドラ一式を削除する。
  - `HideAndSaveBounds()` を `HideWorkspace()` へ整理する。
  - `ShowAndActivate()` のたびに `ApplyDefaultPlacement()` を実行し、現在のモニター構成・タスクバー作業領域に応じた右下初期位置を毎回適用する。
- **`src/NoteShot/App.xaml.cs`（編集）**:
  - `SaveWorkspaceWindowBounds` および `WorkspaceWindow` 生成時の位置保存コールバック渡し、`ApplyUpdatedSettings` 内の `WorkspaceWindowBounds` 引き継ぎ処理を削除する。

### 2.2 共有ドライブ前提の PC 別設定ファイル（`settings.<PC名>.json`）
- **`src/NoteShot/Services/SettingsService.cs`（編集）**:
  - 共有ドライブ（OneDrive / Dropbox / NAS 等）上に配置した実行フォルダを複数 PC で利用しても設定が競合せず、かつ EXE 同階層のポータブル性を完全に維持するため、既定の設定ファイル名を **`settings.<PC名>.json`**（例: `settings.DESKTOP-ABC123.json`）とする。
  - `public static string BuildMachineSettingsFileName(string? machineName = null)` を追加する:
    - `machineName` 省略時は `Environment.MachineName` を使用する。
    - `Path.GetInvalidFileNameChars()` および制御文字を `_` へ置換し、前後空白および末尾のドット・空白を除去する。空になった場合は `"default"` にフォールバックし、`settings.<sanitized>.json` を返す。
  - `public static string GetDefaultSettingsFilePath(string? baseDirectory = null, string? machineName = null)` を追加する。
  - 既存の `settings.json` を利用している環境からのスムーズな移行のため、オプショナルな `legacyFallbackFilePath` を受け取るコンストラクタ `SettingsService(string settingsFilePath, string? legacyFallbackFilePath)` を追加する（既存の `SettingsService(string settingsFilePath)` は後方互換のためそのまま維持）。
  - デフォルトコンストラクタ `SettingsService()` は、`SettingsFilePath = GetDefaultSettingsFilePath()`、フォールバック元として同階層の旧 `settings.json` を設定する。
  - `Load()` の挙動:
    1. `SettingsFilePath`（`settings.<PC名>.json`）が存在する場合はそれを読み込む。
    2. 存在せず、かつ `LegacyFallbackFilePath`（旧 `settings.json`）が存在する場合はそちらを読み込んで初期値として引き継ぐ（他 PC での移行を妨げないよう旧ファイルは削除しない）。
    3. いずれも存在しない、または破損時は既定値へフォールバックする。
  - `App.InitializeSettings()` では `File.Exists(_settingsService.SettingsFilePath)` が `false` の場合に `Load()`（移行または既定値）結果をそのまま `Save(CurrentSettings)` するため、初回起動時に自動でその PC 専用の `settings.<PC名>.json` が生成される。

### 2.3 QR コード読み取り ON/OFF 専用ボタン（「設定」ボタンの左）
- **`src/NoteShot/ViewModels/WorkspaceViewModel.cs`（編集）**:
  - コンストラクタにオプショナル引数 `Func<bool, bool>? qrAutoReadUpdater = null` を追加する（テスト互換性を維持）。
  - `[ObservableProperty] private bool _isQrAutoReadEnabled = true;` を追加し、初期化時に `_settingsAccessor().EnableQrAutoRead` を同期する。
  - 算出プロパティ `QrAutoReadButtonLabel`（`"QR読取 ON"` / `"QR読取 OFF"`）および `QrAutoReadToolTipText`（現在状態とクリックで切替できる案内）を追加する。
  - `[RelayCommand] public void ToggleQrAutoRead()` を追加する:
    - 次の状態 `nextEnabled = !IsQrAutoReadEnabled` を算出し、`qrAutoReadUpdater` が設定されていれば保存を要求する。
    - 成功時は `IsQrAutoReadEnabled = nextEnabled` とし、フローティングフィードバック（`"QRコード自動読み取りをオンにしました"` / `"QRコード自動読み取りをオフにしました"`）を表示する。
    - 保存失敗時は状態を維持し、エラーフィードバック（`"設定の保存に失敗しました。"`）を表示する。
  - `SyncSettings()`（従来の `SyncAutoHideSetting()` に加え `IsQrAutoReadEnabled` も同期、既存呼び出し互換を維持）を整備し、設定画面からの変更もワークスペース側ボタンへ即時反映する。
- **`src/NoteShot/Views/WorkspaceWindow.xaml`（編集）**:
  - 下部アクションバーの右側 `StackPanel`（`Grid.Column="2"`）で「設定」ボタンのすぐ左に `Width="90" Height="90"`, `Margin="0,0,12,0"` の専用ボタンを配置する。
  - ON/OFF 状態が直感的に判別できる専用スタイル `WorkspaceSquareQrToggleButtonStyle` を定義する:
    - **ON 時**: 背景 `#FF172554`（ホバー `#FF1E3A8A`）、枠線 `#FF38BDF8`、明るい QR アイコン（`#FF38BDF8`）と白文字ラベル `"QR読取 ON"`。
    - **OFF 時**: 背景 `#FF1E293B`（ホバー `#FF334155`）、枠線 `#4794A3B8`、控えめなスレート色 QR アイコンと `"QR読取 OFF"`。
- **`src/NoteShot/App.xaml.cs` & `src/NoteShot/Views/SettingsWindow.xaml.cs`（編集）**:
  - `App.TryUpdateQrAutoReadSetting(bool enabled)` を追加し、`CurrentSettings.EnableQrAutoRead` の更新および `_settingsService.Save(CurrentSettings)` による即時永続化を行う（失敗時は元の値へロールバックして `false` を返す）。
  - 設定ウィンドウが開いている間にワークスペース側から QR 設定が切り替えられた場合も不整合が起きないよう、`SettingsWindow.SyncQrAutoRead(bool enabled)` でチェック状態を同期する。

### 2.4 領域選択オーバーレイの拡大ルーペ固定配置（右下固定・接近時左下退避）
- **`src/NoteShot/Services/OverlaySelectionCalculator.cs`（編集）**:
  - 定数を追加: `DefaultLoupeMarginDip = 16.0`, `DefaultLoupeAvoidancePaddingDip = 48.0`。
  - `CalculateLoupePosition` を画面右下固定＋カーソル接近時左下退避ロジックへ変更する:
    - 通常位置: 対象モニター作業領域／境界（`monitorDipBounds`）の右下（`rightX = monitorDipBounds.Right - loupeWidthDip - marginDip`, `bottomY = monitorDipBounds.Bottom - loupeHeightDip - marginDip`）。
    - 左下退避判定: カーソル位置が右下ルーペ領域＋周囲 `avoidancePaddingDip` の退避ゾーン（`cursorDip.X >= rightX - avoidancePaddingDip && cursorDip.Y >= bottomY - avoidancePaddingDip`）へ入った場合は、同一モニターの左下（`leftX = monitorDipBounds.Left + marginDip`, `bottomY`）を返す。
    - 最終座標は `ClampElementToMonitor` で必ずモニター内へ収める。
- **`src/NoteShot/ViewModels/CaptureOverlayViewModel.cs`（編集）**:
  - `UpdateHudAndLoupePositions` の `CalculateLoupePosition` 呼び出しを新シグネチャへ合わせる。

### 2.5 キャプチャ分割ボタンおよび `▽` のホバー時角丸崩れ修正
- **`src/NoteShot/Views/WorkspaceWindow.xaml`（編集）**:
  - `WorkspaceSplitMainButtonStyle` の `ControlTemplate` 内 `RootBorder` に `CornerRadius="9,0,0,9"` を設定する（外枠 `CaptureSplitButtonContainer` の `CornerRadius="10"` / `BorderThickness="1"` の内側へ正確にフィットさせる）。
  - `WorkspaceSplitDropdownButtonStyle` に専用 `ControlTemplate` を定義し、`RootBorder` に `CornerRadius="0,9,9,0"` を設定する。これにより、左右どちらのボタンにホバー／押下しても角が一切はみ出さず滑らかな角丸を維持する。

### 2.6 スクロールバーおよび遅延時間プルダウンのモダン UI 化
- **`src/NoteShot/Themes/ModernControls.xaml`（新規作成）**:
  - アプリ全体で共通利用するモダンダーク UI リソースディクショナリを作成する。
  - **モダン `ScrollBar` 暗黙スタイル（`TargetType="ScrollBar"`）**:
    - 縦（`Width="10"`）・横（`Height="10"`）双方の矢印なしミニマルデザイン。
    - 透明トラック上に角丸ピル型 `Thumb`（`CornerRadius="4"`, `MinHeight="28"` / `MinWidth="28"`）を配置。
    - 通常 `#5594A3B8` → ホバー `#9994A3B8` → ドラッグ中 `#CC38BDF8` で視認性と操作性を両立。
  - **モダン `ContextMenu` / `MenuItem` / `Separator` スタイル**:
    - `ModernDarkContextMenuStyle`: `AllowsTransparency="True"`, `HasDropShadow="False"`, 角丸 `CornerRadius="10"`, 背景 `#F70F172A`, 枠線 `#6694A3B8`, `Padding="5"`, 外側ソフト `DropShadowEffect` 付き。
    - `ModernDarkMenuItemStyle`: 角丸 `CornerRadius="6"`, `Padding="10,7"`, `Margin="0,1"`, ホバー時背景 `#FF1E3A5F`・枠線 `#6638BDF8`・文字色 `#FFF8FAFC`。左アイコン領域をコンパクトに整列。
    - `ModernDarkMenuSeparatorStyle`: `#2E94A3B8` の 1px ライン（上下余白 `4 DIP`）。
- **`src/NoteShot/App.xaml`（編集）**:
  - `<ResourceDictionary.MergedDictionaries>` 経由で `Themes/ModernControls.xaml` をマージし、`WorkspaceWindow` と `SettingsWindow` 双方のスクロールバー等へ自動適用する。
- **`src/NoteShot/Views/WorkspaceWindow.xaml` & `WorkspaceWindow.xaml.cs`（編集）**:
  - `CaptureDelayContextMenu` に `ModernDarkContextMenuStyle`、各遅延メニュー項目（3秒 / 5秒 / 10秒）に `ModernDarkMenuItemStyle` と控えめな時計ベクターアイコン（または秒数バッジ）を適用する。
  - サムネイルカードの右クリック `ContextMenu` にも `ModernDarkContextMenuStyle` / `ModernDarkMenuItemStyle` / `ModernDarkMenuSeparatorStyle` を適用して外観を統一する。
  - `OnCaptureDelayDropdownButtonClick` で `CaptureDelayContextMenu.PlacementTarget = CaptureSplitButtonContainer`、`Placement = PlacementMode.Top`、`VerticalOffset = -4` を設定し、キャプチャボタンの左端に揃って上方向へ開くようにする。

### 2.7 設定画面内でのバージョン番号表示項目
- **`src/NoteShot/Services/AppVersionProvider.cs`（新規作成）**:
  - `GetDisplayVersion()` / `FormatDisplayVersion(string? rawVersion, Version? fallbackVersion = null)` を実装し、アセンブリの `AssemblyInformationalVersionAttribute`（`+` 以降のメタデータ除去対応）または `AssemblyName.Version` から `v1.0.0` 形式のバージョン文字列を返す。
- **`src/NoteShot/ViewModels/SettingsViewModel.cs`（編集）**:
  - コンストラクタにオプショナル引数 `string? appVersionText = null, string? settingsFileName = null` を追加（既存テストとの互換性を完全維持）。
  - `public string AppVersionText { get; }`（既定: `AppVersionProvider.GetDisplayVersion()`）および `public string SettingsFileNameText { get; }`（現在使用中の PC 別設定ファイル名）を公開する。
- **`src/NoteShot/App.xaml.cs`（編集）**:
  - `ShowSettingsWindow` で `SettingsViewModel` 生成時に `AppVersionProvider.GetDisplayVersion()` および `Path.GetFileName(_settingsService.SettingsFilePath)` を渡す。
- **`src/NoteShot/Views/SettingsWindow.xaml`（編集）**:
  - 左サイドナビゲーションを 2 段 `Grid` 構成とし、最下部に現在のバージョン番号（例: `NoteShot v1.0.0`）を常時控えめに表示する。
  - 「一般・起動」カテゴリ（`IsGeneralSelected`）の最下部に「バージョン情報」セクションカードを追加し、アプリ名・バージョン番号（`AppVersionText`）・設定ファイル名（`SettingsFileNameText`）・ライセンス（`MIT License`）を確認できるようにする。

### 2.8 バージョン v1.0.0 更新およびドキュメント同期（実装完了時に更新）
- **`Directory.Build.props`（編集）**:
  - `<Version>1.0.0</Version>`, `<InformationalVersion>1.0.0</InformationalVersion>`, `<AssemblyVersion>1.0.0.0</AssemblyVersion>`, `<FileVersion>1.0.0.0</FileVersion>` の 4 項目を同期更新する。
- **`CHANGELOG.md`（編集）**:
  - `## [1.0.0] - 2026-12-15` セクションをエンドユーザー向け表現で追加し、最上部に空の `## [Unreleased]` を配置する。
- **`docs/basic_design.md` / `README.md` / `docs/PROJECT.md`（編集）**:
  - ワークスペースの右下固定配置・移動廃止、PC 別設定ファイル（`settings.<PC名>.json`）、QR 読取トグルボタン、右下固定／左下退避ルーペ、モダン UI、設定画面のバージョン情報表示を各ドキュメントへ同期反映する。

---

## 3. 単体テスト計画（`tests/NoteShot.Tests/`）
1. **`tests/NoteShot.Tests/SettingsServiceTests.cs`（編集）**:
   - `BuildMachineSettingsFileName` の通常 PC 名・不正文字混在・空文字フォールバック検証を追加。
   - 異なる PC 名で個別の設定ファイルが分離保存・読み込みされることを検証。
   - PC 専用設定ファイルが存在せず旧 `settings.json` が存在する場合に、旧設定を引き継いで読み込み・PC 専用ファイルへ保存でき、旧ファイルが破壊されないことを検証。
   - 廃止した `WorkspaceWindowBounds` アサーションを整理。
2. **`tests/NoteShot.Tests/WorkspaceWindowBoundsCalculatorTests.cs`（編集）**:
   - `CalculateBottomRightPlacement` により通常解像度・高 DPI（150%）・マルチモニター優先指定・極小作業領域クランプのいずれでも常に作業領域右下へ配置されることを検証。
3. **`tests/NoteShot.Tests/OverlaySelectionCalculatorTests.cs`（編集）**:
   - 拡大ルーペが通常時はモニター右下へ固定配置され、カーソルが右下退避ゾーンへ接近・進入したときのみ左下へ移動し、離れると右下へ戻ることを検証（マルチモニター負座標・端クランプ含む）。
4. **`tests/NoteShot.Tests/WorkspaceViewModelTests.cs`（編集）**:
   - `ToggleQrAutoRead` による ON/OFF 切替、保存コールバック呼び出し、成功時ラベル／ツールチップ／フィードバック更新、保存失敗時の状態ロールバックおよびエラーフィードバック、`SyncSettings` による外部設定反映を検証。
5. **`tests/NoteShot.Tests/AppVersionProviderTests.cs`（新規作成）** および **`tests/NoteShot.Tests/SettingsViewModelTests.cs`（編集）**:
   - `AppVersionProvider.FormatDisplayVersion` の各種入力（`1.0.0`, `v1.0.0`, `1.0.0+abc123`, フォールバック `Version`）を検証。
   - `SettingsViewModel` の `AppVersionText` および `SettingsFileNameText` の公開値を検証。

---

## 4. 検証手順
1. `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers`
   - 警告 0・エラー 0 でビルド成功すること。
2. `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers`
   - 既存テストおよび追加テストを含め全件 PASS すること。
3. 実機目視・動作確認ポイント（ユーザー確認向け）:
   - ワークスペースが常に右下初期位置に開き、ドラッグ移動しないこと。
   - 実行フォルダに `settings.<PC名>.json` が生成され、設定変更がそこへ保存されること。
   - 設定ボタン左の QR 読取ボタンで ON/OFF が即座に切り替わり、設定画面とも同期すること。
   - 領域選択時に拡大ルーペが画面右下に固定表示され、カーソルを右下へ近づけると左下へ移動すること。
   - キャプチャボタンと `▽` のホバー時に角丸が崩れないこと。
   - スクロールバーおよび遅延時間選択プルダウンがモダンなダーク外観で表示されること。
   - 設定画面内で `v1.0.0` が確認できること。
