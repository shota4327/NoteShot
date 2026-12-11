# Issue #9 検証報告: アプリアイコン（icon.ico）の組み込みおよび配布ビルド方針の明文化

## 1. 実施した変更内容
1. **アプリアイコン組み込み**
   - `src/NoteShot/NoteShot.csproj` に `<ApplicationIcon>..\..\icon.ico</ApplicationIcon>` および `<Resource Include="..\..\icon.ico" Link="Assets\icon.ico" />` を追加し、実行可能ファイルアイコンおよび埋め込みリソースとして組み込みました。
   - 更新された `icon.png` も合わせて反映しています。
2. **配布ビルド方針の明文化**
   - `GEMINI.md`、`docs/basic_design.md`、`README.md`、`docs/PROJECT.md` を更新し、配布ビルドは原則としてフレームワーク依存版（`dist/NoteShot/`）のみとし、自己完結・単一実行ファイル版のビルドはユーザーから明示的な指示があった場合のみ実行する方針を明記しました。
3. **SHA-256 Git リポジトリにおける SourceLink ビルドエラー解消**
   - SHA-256 形式（64 文字ハッシュ）の Git コミットに対して .NET 10 SDK 同梱の `Microsoft.SourceLink.GitHub` がエラーを出す問題に対処するため、`Directory.Build.props` に `EnableSourceControlManagerQueries=false` および `EnableSourceLink=false` を追加しました。
4. **バージョン・変更履歴・スモークテスト更新**
   - `Directory.Build.props` の 4 つのバージョン項目を `0.1.1`（`0.1.1.0`）へ更新し、`CHANGELOG.md` に `## [0.1.1] - 2026-12-11` を追加しました。
   - `tests/NoteShot.Tests/SmokeTests.cs` のバージョン検証を柔軟かつ確実なアサーションへ更新しました。

## 2. 検証結果
- **ソリューションビルド**:
  - `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers`
  - 結果: **警告 0、エラー 0 で成功**
- **単体テスト**:
  - `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers`
  - 結果: **合計 3 件、合格 3、失敗 0、スキップ 0（100% PASS）**
- **配布ビルド（フレームワーク依存版のみ）**:
  - `powershell -ExecutionPolicy Bypass -File .\build.ps1`
  - 結果: `C:\Git\NoteShot\dist\NoteShot\NoteShot.exe`（v0.1.1、`0.32 MB`）の生成を確認（`icon.ico` リソース埋め込みに伴い `0.16 MB` → `0.32 MB` に増加）。
