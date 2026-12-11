# Issue #6 追加改修 検証報告 (-2): ワークスペースウィンドウ UI 刷新＆自動フェードクローズ

## 1. 実装サマリ
GitHub Issue #6 の追加改修（Plan `-2` および追加微調整）として、ワークスペースウィンドウをシンプルなフレームレスパネル（横長初期サイズ `680 × 460 DIP`）へ刷新し、4 秒表示＋1 秒フェードアウト（合計 5 秒）による自動クローズを実装しました。

### 主な変更内容
1. **タイトルバー・ヘッダー・検索バー・ステータスバーの廃止とフレームレス化**
   - [WorkspaceWindow.xaml](file:///c:/Git/NoteShot/src/NoteShot/Views/WorkspaceWindow.xaml) を `WindowStyle="None"`、`AllowsTransparency="True"`、`Background="Transparent"`、横長初期サイズ `680 × 460 DIP`（[WorkspaceWindowBounds.cs](file:///c:/Git/NoteShot/src/NoteShot/Models/WorkspaceWindowBounds.cs) 既定値同期）の角丸ダークカードへ刷新しました。
   - タイトルバー（最小化・最大化・閉じるボタン含む）、上部ヘッダー（「ワークスペース」タイトル・件数バッジ・上部ボタン群）、検索バー（`Ctrl+F` 等）、下部ステータスバーをすべて廃止しました。
   - 余白ドラッグによるウィンドウ移動および外周の非侵入型リサイズ `Thumb` によるサイズ変更に対応し、位置・サイズ記憶を引き続き利用できます。

2. **下部への大型正方形アイコンボタン配置（左詰め・右詰め）**
   - ウィンドウ下部に左詰め（「**キャプチャ**」「**フォルダを開く**」）と右詰め（「**閉じる**」）で 3 つの大きめ正方形ボタン（`90 × 90 DIP`、ベクターアイコン＋日本語ラベルの縦積み）を配置し、下部ボタン以外はすべて仮想化サムネイル一覧表示へ統一しました。

3. **検索機能の整理・簡素化**
   - [WorkspaceQueryService.cs](file:///c:/Git/NoteShot/src/NoteShot/Services/WorkspaceQueryService.cs) から検索クエリフィルタを除去し、`OrderItems` と `GroupItems` による降順整列＆日付グループ分類へ簡素化しました。
   - [WorkspaceViewModel.cs](file:///c:/Git/NoteShot/src/NoteShot/ViewModels/WorkspaceViewModel.cs) から検索・件数表示・ステータスバー用の不要プロパティおよびコマンドを削除しました。

4. **4 秒表示 → 1 秒フェードアウト（計 5 秒）の自動クローズ制御**
   - [WorkspaceAutoHidePolicy.cs](file:///c:/Git/NoteShot/src/NoteShot/Services/WorkspaceAutoHidePolicy.cs) にタイミング定数（`DisplayDuration = 4秒`、`FadeOutDuration = 1秒`、`TotalDuration = 5秒`）および一時停止・世代一致判定ロジックを定義しました。
   - [WorkspaceWindow.xaml.cs](file:///c:/Git/NoteShot/src/NoteShot/Views/WorkspaceWindow.xaml.cs) にタイマー＋世代管理付き `DoubleAnimation` フェード制御を実装し、マウスホバー・コンテキストメニュー表示・名前変更・ドラッグ／リサイズ操作中は即座に `Opacity = 1.0` へ復帰して一時停止し、操作終了・カーソル離脱後に再度 4 秒待機＋1 秒フェードを開始するようにしました。

5. **ドキュメント同期**
   - 同一 PR 内の追加改修のため [Directory.Build.props](file:///c:/Git/NoteShot/Directory.Build.props) は `0.7.0`（`0.7.0.0`）を維持したまま、[CHANGELOG.md](file:///c:/Git/NoteShot/CHANGELOG.md)・[PROJECT.md](file:///c:/Git/NoteShot/docs/PROJECT.md)・[basic_design.md](file:///c:/Git/NoteShot/docs/basic_design.md) を最新仕様へ同期しました。

---

## 2. ビルド・単体テスト検証結果

### ビルド検証
- 実行コマンド: `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers`
- 結果: **成功（警告 0・エラー 0）**

### 単体テスト検証
- 実行コマンド: `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers`
- 結果: **全 199 件 PASS（失敗 0・スキップ 0・合計 199）**
  - 新規追加: [WorkspaceAutoHidePolicyTests.cs](file:///c:/Git/NoteShot/tests/NoteShot.Tests/WorkspaceAutoHidePolicyTests.cs)（4 秒／1 秒／5 秒定数、操作中一時停止判定、世代不一致／非表示キャンセル判定）
  - 更新: [WorkspaceQueryServiceTests.cs](file:///c:/Git/NoteShot/tests/NoteShot.Tests/WorkspaceQueryServiceTests.cs)、[WorkspaceViewModelTests.cs](file:///c:/Git/NoteShot/tests/NoteShot.Tests/WorkspaceViewModelTests.cs)

---

## 3. 実機・手動確認項目（ユーザーレビュー用）
1. タイトルバー・タイトル表示・件数表示・検索欄・ステータスバーが表示されず、下部ボタン以外はすべてサムネイル表示になっていること（初期サイズが横長 `680 × 460` で表示されること）。
2. ウィンドウ下部に左詰めで「キャプチャ」「フォルダを開く」、右詰めで「閉じる」のアイコン付き大きめ正方形ボタンが配置され、それぞれ領域撮影・保存先フォルダ起動・トレイ格納が動作すること。
3. ウィンドウ表示後、カーソルを乗せない状態で 4 秒間表示されたあと 1 秒かけて透明になり、合計 5 秒後に自動で閉じること。
4. 表示中やフェード中にカーソルを乗せたり右クリック・リネーム・D&D 操作をすると不透明へ戻って閉じず、カーソルが離れると再度 4 秒＋1 秒で自動で閉じること。
