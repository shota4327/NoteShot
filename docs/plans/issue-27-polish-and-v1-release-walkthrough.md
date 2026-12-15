# Issue #27 検証報告: v1.0.0 リリースに向けた微調整・UI 磨き込み・PC 別設定対応

## 1. 実装概要
GitHub Issue #27 の全 8 項目を実装し、NoteShot の初回正式版 **v1.0.0** に向けたバージョン更新およびドキュメント同期を完了しました。

### 主な変更点
1. **ワークスペースウィンドウの右下固定配置・位置記憶廃止・移動無効化**
   - [AppSettings.cs](file:///c:/Git/NoteShot/src/NoteShot/Models/AppSettings.cs) から `WorkspaceWindowBounds` を削除し、位置記憶を廃止しました。
   - [WorkspaceWindowBoundsCalculator.cs](file:///c:/Git/NoteShot/src/NoteShot/Services/WorkspaceWindowBoundsCalculator.cs) を `CalculateBottomRightPlacement` へ整理し、表示のたびに現在のモニター作業領域の右下（余白 `20 DIP`）へ既定サイズ（`680 × 460 DIP`、狭小画面ではクランプ）で配置するようにしました。
   - [WorkspaceWindow.xaml](file:///c:/Git/NoteShot/src/NoteShot/Views/WorkspaceWindow.xaml) および [WorkspaceWindow.xaml.cs](file:///c:/Git/NoteShot/src/NoteShot/Views/WorkspaceWindow.xaml.cs) から余白ドラッグ移動（`OnSurfaceMouseLeftButtonDown`）およびリサイズハンドル一式を削除しました。また、下部ボタン 5 個が収まるよう最小幅 `MinWidth` を `580.0` へ引き上げました。

2. **共有ドライブ前提の PC 別設定ファイル（`settings.<PC名>.json`）**
   - [SettingsService.cs](file:///c:/Git/NoteShot/src/NoteShot/Services/SettingsService.cs) に `BuildMachineSettingsFileName` および `GetDefaultSettingsFilePath` を実装し、EXE 同階層の `settings.<PC名>.json` を既定設定ファイルとしました。
   - 新規 PC 環境で `settings.<PC名>.json` が未作成かつ従来の `settings.json` が存在する場合は、初回読み込み時に `LegacyFallbackFilePath` から設定を引き継ぎ、旧ファイルは他 PC での移行を妨げないよう残置します。

3. **QR コード読み取り ON/OFF 専用ボタンの追加**
   - [WorkspaceViewModel.cs](file:///c:/Git/NoteShot/src/NoteShot/ViewModels/WorkspaceViewModel.cs) に `IsQrAutoReadEnabled`、`QrAutoReadButtonLabel`、`QrAutoReadToolTipText`、`ToggleQrAutoReadCommand`、および `SyncSettings` を追加しました。
   - [WorkspaceWindow.xaml](file:///c:/Git/NoteShot/src/NoteShot/Views/WorkspaceWindow.xaml) の下部右詰めエリアで「設定」ボタンのすぐ左に `WorkspaceSquareQrToggleButtonStyle` を適用した専用ボタンを配置しました。
   - [App.xaml.cs](file:///c:/Git/NoteShot/src/NoteShot/App.xaml.cs) の `TryUpdateQrAutoReadSetting` および [SettingsWindow.xaml.cs](file:///c:/Git/NoteShot/src/NoteShot/Views/SettingsWindow.xaml.cs) の `SyncQrAutoRead` により、切替時の即時保存と設定画面との同期を実装しました。

4. **領域選択時の拡大ルーペの画面右下固定表示（接近時左下退避）**
   - [OverlaySelectionCalculator.cs](file:///c:/Git/NoteShot/src/NoteShot/Services/OverlaySelectionCalculator.cs) の `CalculateLoupePosition` を変更し、通常時はモニター右下（余白 `16 DIP`）へ固定表示し、カーソルが右下退避ゾーン（周囲 `48 DIP`）へ入った場合のみ左下へ移動させるようにしました。

5. **キャプチャボタンおよび遅延キャプチャ `▽` ホバー時の角丸崩れ修正**
   - [WorkspaceWindow.xaml](file:///c:/Git/NoteShot/src/NoteShot/Views/WorkspaceWindow.xaml) の `WorkspaceSplitMainButtonStyle` に `CornerRadius="9,0,0,9"`、`WorkspaceSplitDropdownButtonStyle` に専用テンプレート（`CornerRadius="0,9,9,0"`）を設定し、ホバー／押下時に外枠の角丸からはみ出さないよう修正しました。

6. **スクロールバーおよび遅延時間選択プルダウンのモダン UI 化**
   - [ModernControls.xaml](file:///c:/Git/NoteShot/src/NoteShot/Themes/ModernControls.xaml) を新規作成し、[App.xaml](file:///c:/Git/NoteShot/src/NoteShot/App.xaml) でマージしました。
   - アプリ全体の `ScrollBar` を矢印なしのスリムなダークテーマ調ピル型スクロールバーへ統一し、遅延時間選択メニュー（`CaptureDelayContextMenu`）およびサムネイル右クリックメニューに `ModernDarkContextMenuStyle` / `ModernDarkMenuItemStyle` / `ModernDarkMenuSeparatorStyle` を適用しました。
   - 遅延時間選択メニューの配置は、Windows の `MenuDropAlignment` 設定やドロップシャドウ余白（`10 DIP`）の影響を受けずにキャプチャボタン（ウィンドウ左端側）へ見た目上の左端が自然に揃うよう、`PlacementMode.Custom`（`PlaceCaptureDelayContextMenu` および [WorkspaceWindowBoundsCalculator.cs](file:///c:/Git/NoteShot/src/NoteShot/Services/WorkspaceWindowBoundsCalculator.cs) のオフセット算出ヘルパー）で制御するようにしました。

7. **設定画面内でのバージョン番号表示項目の追加**
   - [AppVersionProvider.cs](file:///c:/Git/NoteShot/src/NoteShot/Services/AppVersionProvider.cs) を新規作成し、`v1.0.0` 形式のバージョン表示文字列を取得できるようにしました。
   - [SettingsViewModel.cs](file:///c:/Git/NoteShot/src/NoteShot/ViewModels/SettingsViewModel.cs) と [SettingsWindow.xaml](file:///c:/Git/NoteShot/src/NoteShot/Views/SettingsWindow.xaml) を更新し、左ナビゲーション下部および「一般・起動」カテゴリ内の「バージョン情報」カードでバージョン番号および使用中の設定ファイル名を確認できるようにしました。

8. **v1.0.0 バージョン更新およびドキュメント同期**
   - [Directory.Build.props](file:///c:/Git/NoteShot/Directory.Build.props) の 4 つのバージョン項目を `1.0.0`（`1.0.0.0`）へ更新しました。
   - [CHANGELOG.md](file:///c:/Git/NoteShot/CHANGELOG.md)、[basic_design.md](file:///c:/Git/NoteShot/docs/basic_design.md)、[README.md](file:///c:/Git/NoteShot/README.md)、[PROJECT.md](file:///c:/Git/NoteShot/docs/PROJECT.md) を最新仕様へ更新しました。

---

## 2. ビルド・単体テスト検証結果

### 2.1 ビルド検証
- コマンド: `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers`
- 結果: **成功（0 個の警告、0 エラー）**

### 2.2 単体テスト検証
- コマンド: `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers`
- 結果: **全 382 件 合格（失敗: 0、スキップ: 0）**
- 追加・更新した主なテスト:
  - [AppVersionProviderTests.cs](file:///c:/Git/NoteShot/tests/NoteShot.Tests/AppVersionProviderTests.cs): バージョン文字列整形および `v1.0.0` 取得検証
  - [SettingsServiceTests.cs](file:///c:/Git/NoteShot/tests/NoteShot.Tests/SettingsServiceTests.cs): PC 名サニタイズ、共有フォルダでの PC 別設定分離、旧 `settings.json` からの引き継ぎ検証
  - [WorkspaceWindowBoundsCalculatorTests.cs](file:///c:/Git/NoteShot/tests/NoteShot.Tests/WorkspaceWindowBoundsCalculatorTests.cs): 右下固定配置、高 DPI、マルチモニター、狭小作業領域クランプ、遅延メニュー左端揃えオフセット（100% / 150% DPI）検証
  - [OverlaySelectionCalculatorTests.cs](file:///c:/Git/NoteShot/tests/NoteShot.Tests/OverlaySelectionCalculatorTests.cs): 拡大ルーペ右下固定・カーソル接近時左下退避・負座標モニター境界クランプ検証
  - [WorkspaceViewModelTests.cs](file:///c:/Git/NoteShot/tests/NoteShot.Tests/WorkspaceViewModelTests.cs): QR 読取ボタン ON/OFF 切替、保存失敗時ロールバック、`SyncSettings` 同期検証
  - [SettingsViewModelTests.cs](file:///c:/Git/NoteShot/tests/NoteShot.Tests/SettingsViewModelTests.cs): `AppVersionText` および `SettingsFileNameText` の公開値検証
