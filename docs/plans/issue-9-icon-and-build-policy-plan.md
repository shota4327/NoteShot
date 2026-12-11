# Issue #9 実装計画: アプリアイコン（icon.ico）の組み込みおよび配布ビルド方針の明文化

## 1. 目的
- プロジェクトルートに配置された `icon.ico` を NoteShot の実行可能ファイルアイコン（`<ApplicationIcon>`）および埋め込みリソース（`Assets\icon.ico`）として組み込む。
- 配布用ビルド成果物について、原則として**フレームワーク依存版（`dist/NoteShot/`）のみ**をビルドし、単一実行ファイル（自己完結版）のビルドはユーザーから明示的な指示があったときのみ実行する運用方針を関連ドキュメントに明文化する。

## 2. 変更対象ファイル
1. `src/NoteShot/NoteShot.csproj`
   - `<PropertyGroup>` に `<ApplicationIcon>..\..\icon.ico</ApplicationIcon>` を追加。
   - `<ItemGroup>` に `<Resource Include="..\..\icon.ico" Link="Assets\icon.ico" />` を追加（`icon.png` も UI 表示用正本として維持）。
2. `Directory.Build.props`
   - バージョン 4 項目（`Version`, `InformationalVersion`, `AssemblyVersion`, `FileVersion`）を `0.1.0` → `0.1.1`（`0.1.1.0`）へ同期更新。
3. `tests/NoteShot.Tests/SmokeTests.cs`
   - バージョン検証テストを特定の固定パッチバージョンに依存しない堅牢な検証へ改善。
4. `GEMINI.md`
   - 第2章に「原則フレームワーク依存版のみビルド、単一実行ファイル版は明示的指示時のみ」を追記。
   - 第4章 5項（アプリアイコン）を `icon.ico` 組み込み済みの現行仕様へ更新。
5. `docs/basic_design.md`
   - 5.4節（アプリアイコン）を更新し、配布ビルド方針を追記。
6. `README.md`
   - 配布用バイナリ出力手順にフレームワーク依存版を原則とする旨を明記。
7. `docs/PROJECT.md`
   - Phase 0 のアイコン項目を `icon.png` および `icon.ico` 組み込み済みへ更新。
8. `CHANGELOG.md`
   - `## [0.1.1] - 2026-12-11` セクションを追加（エンドユーザー向け記述）。

## 3. 検証計画
1. `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers`: 警告 0・エラー 0 でビルド成功すること。
2. `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers`: 全単体テストが 100% PASS すること。
3. `powershell -ExecutionPolicy Bypass -File .\build.ps1`: フレームワーク依存版のみを実行し、`dist\NoteShot\NoteShot.exe`（v0.1.1）が正常生成されること。
