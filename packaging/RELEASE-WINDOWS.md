# AstroFrame for Windows インストーラー exe 配布手順書

本手順書は、GitHub Releases 向けの Windows 版インストーラー（`AstroFrame-<version>-windows-x64-setup.exe` および `AstroFrame-<version>-windows-arm64-setup.exe`）の生成・検証・Mac 版 DMG との同時添付・リリースノート作成手順をまとめたものである。

> **注記（ARM64 版）**: Windows ARM64 版（インストーラー exe および Store `x64|ARM64` バンドル）は**実機未検証**である。CI（`windows-11-arm`）および ARM64 実機でビルド・起動・主要機能の確認を済ませてから正式配布すること。

## 配布方針

- **対象環境**: Windows 10 バージョン 1809（ビルド 17763）以降 / Windows 11（x64 / ARM64、ARM64 版は実機未検証）
- **配布形態**: WinUI 3 unpackaged（パッケージなし）・自己完結型 publish を NSIS 3 インストーラー exe に同梱（利用者に .NET ランタイムおよび Windows App SDK ランタイムの事前導入を求めない）
- **インストール先**: ユーザー単位（`%LocalAppData%\Programs\AstroFrame`、管理者権限不要）
- **署名方式**: **未署名**（コード署名証明書未導入のため、初回実行時に Windows Defender SmartScreen 警告が表示される）
- **配布先**: GitHub Releases（共通タグ 1 リリースに Windows x64 インストーラー exe・`.sha256`、Windows arm64 インストーラー exe・`.sha256`、Mac 版 DMG・`.sha256` の 6 ファイルを同時添付）
- **既存 MSIX 経路との関係**: Microsoft Store 向け MSIX バンドルビルド（`packaging/build-store-package.ps1`、既定 `x64|ARM64` バンドル・単一指定も可）および自己署名 MSIX（`packaging/build-msix.ps1`、`-Platform x64` / `-Platform ARM64`）、`src/AstroFrame.App/AstroFrame.App.csproj` の既定値 `WindowsPackageType=MSIX` はそのまま維持する。unpackaged ビルドは `dotnet publish` 時のプロパティ上書き（`-p:WindowsPackageType=None` 等）で行う。

## 1. ローカル Windows でのインストーラー生成手順

### 前提

- Windows 10 / 11（x64）
- .NET 11 SDK がインストールされていること
- NSIS 3（`makensis.exe`）がインストールされていること

NSIS の導入例（いずれか）:

```powershell
# winget
winget install NSIS.NSIS

# Chocolatey
choco install nsis -y
```

公式サイト（https://nsis.sourceforge.io/Download）からの導入でも可。インストール後、`makensis.exe` が見つからない場合はインストール先（既定: `C:\Program Files (x86)\NSIS`）を PATH に追加し、ターミナルを開き直すこと。

### 一括生成コマンド

リポジトリルートで以下を実行する（Windows PowerShell 5.1 推奨）。

```powershell
# Windows x64（既定）
./packaging/build-installer.ps1

# Windows ARM64（実機未検証）
./packaging/build-installer.ps1 -RuntimeIdentifier win-arm64 -Platform ARM64
```

バージョンを明示指定する場合:

```powershell
./packaging/build-installer.ps1 -Version 0.1.0
./packaging/build-installer.ps1 -Version 0.1.0 -RuntimeIdentifier win-arm64 -Platform ARM64
```

環境変数 `ASTROFRAME_VERSION` でも指定できる。省略時は `src/AstroFrame.Core/Models/AppSettings.cs` の `CurrentVersion` が使われる。

個別に実行する場合:

```powershell
# アイコン（AstroFrame.ico）のみ生成（非圧縮 32-bit DIB、16〜256px）
./packaging/build-icon.ps1

# unpackaged publish のみ実行（出力先: dist/windows-unpackaged/）
./packaging/build-unpackaged.ps1 -Version 0.1.0

# 既存の dist/windows-unpackaged/ から NSIS インストーラーのみ生成
./packaging/build-installer.ps1 -Version 0.1.0 -SkipPublish -SkipTests
```

> **アイコン生成について**: `build-icon.ps1` は既定で `docs/store-assets/icon-1024.png`（1024×1024 px）からマルチ解像度（16, 24, 32, 48, 64, 128, 256 px）の非圧縮 32-bit BGRA BMP/DIB 形式 `.ico` を生成する。NSIS 3 の `MUI_ICON` / `MUI_UNICON` は PNG 圧縮された ICO レイヤーでリソースエラーになることがあるため、非圧縮形式で出力している。任意の既存 `.ico` を使う場合は `-IconPath` で指定する。

### 生成物

- `dist/windows-unpackaged/`（自己完結型 unpackaged publish 出力一式）
- `dist/windows/AstroFrame-<version>-windows-x64-setup.exe`
- `dist/windows/AstroFrame-<version>-windows-x64-setup.exe.sha256`
- `dist/windows/AstroFrame-<version>-windows-arm64-setup.exe`（ARM64 指定時・実機未検証）
- `dist/windows/AstroFrame-<version>-windows-arm64-setup.exe.sha256`（ARM64 指定時）

### PowerShell でのチェックサム検証

```powershell
# x64（ARM64 の場合はファイル名を windows-arm64-setup.exe に読み替える）
$file = "dist\windows\AstroFrame-0.1.0-windows-x64-setup.exe"
$expected = ((Get-Content "$file.sha256" -Raw).Trim() -split '\s+')[0].ToLowerInvariant()
$actual = (Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant()
if ($actual -eq $expected) { "OK: $actual" } else { "NG: expected=$expected actual=$actual" }
```

## 2. GitHub Actions での生成手順

GitHub App の `workflows` 権限不足のため、ワークフロー案は `packaging/` 配下に置かれている。管理者が手動で `.github/workflows/` へコピーしてコミット・プッシュすること。

### 案 A: OS 別ワークフロー（単体）

- Windows 版案: `packaging/windows-build.yml` → `.github/workflows/windows-build.yml`
- Mac 版案: `packaging/macos/macos-build.yml` → `.github/workflows/macos-build.yml`

```bash
cp packaging/windows-build.yml .github/workflows/windows-build.yml
cp packaging/macos/macos-build.yml .github/workflows/macos-build.yml
```

### 案 B: 両 OS 1 ワークフロー案（2 ジョブ構成・推奨）

- 統合案: `packaging/release-build-all.yml` → `.github/workflows/release-build-all.yml`

```bash
cp packaging/release-build-all.yml .github/workflows/release-build-all.yml
```

`build-windows`（matrix: `x64` は `windows-latest`、`arm64` は `windows-11-arm`、`fail-fast: false`）と `build-macos`（`macos-15`）を並列実行し、`version` 入力を共通で渡せる。片方の OS だけビルドしたい場合は `build_windows` / `build_macos` の boolean 入力で切り替えられる。なお `windows-11-arm` 上での NSIS 導入（`choco` → `winget` → SourceForge zip フォールバック）およびビルドは CI 未検証である。

### OS 別案と統合案の比較と推奨

| 観点 | 案 A: OS 別（`windows-build.yml` + `macos-build.yml`） | 案 B: 統合（`release-build-all.yml`） |
|---|---|---|
| リリース時の実行回数 | 2 回（バージョン入力ミスに注意） | 1 回（共通 `version` で同時ビルド） |
| 片側 OS だけの再実行 | 対象ワークフローを再実行 | `build_windows` / `build_macos` を片方 OFF にして実行 |
| 失敗時の切り分け | 独立 | ジョブ・matrix 単位で独立（`fail-fast: false`、再実行も個別可能） |
| 既存構成との互換 | `macos-build.yml` をそのまま活かせる | 1 ファイルに集約でき管理しやすい |

**推奨**: GitHub Releases で Windows x64 / ARM64 版と Mac 版を共通タグ 1 リリースへ同時添付する運用方針のため、**案 B（`release-build-all.yml`）を推奨**する。Windows 内は `matrix`（`x64` / `arm64`）で並列化し、Windows（PowerShell + NSIS）と macOS（bash + codesign + DMG）は別ジョブに分けて条件分岐の複雑化を避けている。ただし、開発中の単発確認や既存 `macos-build.yml` を独立して回したい場合は案 A も併用できる。

### 実行と artifact 取得

いずれも**手動実行（`workflow_dispatch`）のみ**で、GitHub Releases の自動作成・自動添付は行わない。

1. GitHub リポジトリの **Actions** タブを開く。
2. 対象ワークフローを選び、**Run workflow** をクリックして必要に応じて `version` を指定する。
3. 完了後、サマリ画面下部の **Artifacts** から以下をダウンロード・展開する。
   - `AstroFrame-Windows-x64`（`windows-x64-setup.exe` と `.sha256`）
   - `AstroFrame-Windows-arm64`（`windows-arm64-setup.exe` と `.sha256`、実機未検証）
   - `AstroFrame-macOS-arm64`（`.dmg` と `.dmg.sha256`）
4. 各ファイルの SHA-256 チェックサムが一致することを確認する。

## 3. 1 つの GitHub Release への同時添付手順

1. リポジトリの **Releases** → **Draft a new release** を開く。
2. 共通タグを作成する（例: `v0.1.0`）。
3. タイトルに `AstroFrame v<version>` 等を入力する。
4. 検証済みの以下 **6 ファイル**を添付する。
   - `AstroFrame-<version>-windows-x64-setup.exe`
   - `AstroFrame-<version>-windows-x64-setup.exe.sha256`
   - `AstroFrame-<version>-windows-arm64-setup.exe`
   - `AstroFrame-<version>-windows-arm64-setup.exe.sha256`
   - `AstroFrame-<version>-macos-arm64.dmg`
   - `AstroFrame-<version>-macos-arm64.dmg.sha256`
5. 下のテンプレートを参考にリリースノートを記入し、公開する。

### リリースノート文面案（Windows x64 / ARM64 / Mac 同時配布）

````markdown
## 対応環境

- **Windows (x64)**: Windows 10 バージョン 1809（ビルド 17763）以降 / Windows 11（x64）
- **Windows (ARM64)**: Windows 11（ARM64、※実機未検証の場合はその旨を明記）
- **Mac**: Apple Silicon Mac（arm64）、macOS 13（Ventura）以降
- いずれも自己完結型のため、.NET ランタイムの事前導入は不要です。

## 添付ファイル

- Windows x64: `AstroFrame-<version>-windows-x64-setup.exe` / `.sha256`
- Windows ARM64: `AstroFrame-<version>-windows-arm64-setup.exe` / `.sha256`
- Mac: `AstroFrame-<version>-macos-arm64.dmg` / `.sha256`

## Windows 版のインストール

1. 環境に合わせて `AstroFrame-<version>-windows-x64-setup.exe`（Intel/AMD PC）または `AstroFrame-<version>-windows-arm64-setup.exe`（ARM64 PC）をダウンロードします。
2. 必要に応じて下のチェックサムでファイルが破損・改ざんされていないことを確認します。
3. インストーラーを実行し、画面の案内に従ってインストールします（ユーザー単位のため管理者権限は不要です。インストール先: `%LocalAppData%\Programs\AstroFrame`）。
4. 更新時は新しいインストーラーをそのまま上書き実行できます（設定・履歴は保持されます）。

### 初回起動・実行時の注意（Windows Defender SmartScreen）

本インストーラーはコード署名証明書で署名していないため、初回実行時に「Windows によって PC が保護されました」という SmartScreen 警告が表示されます。

1. 警告画面の **「詳細情報」** をクリックします。
2. 内容（発行元: 不明な発行元、アプリ名）を確認のうえ、**「実行」** をクリックして進めます。

### Windows 版 SHA-256 チェックサム確認

ダウンロードした `.exe` と `.sha256` を同じフォルダに置き、PowerShell で次を実行してください（ARM64 版はファイル名を `windows-arm64-setup.exe` に読み替えてください）。

```powershell
$f = "AstroFrame-<version>-windows-x64-setup.exe"
$expected = ((Get-Content "$f.sha256" -Raw).Trim() -split '\s+')[0].ToLowerInvariant()
$actual = (Get-FileHash $f -Algorithm SHA256).Hash.ToLowerInvariant()
if ($actual -eq $expected) { "OK: $actual" } else { "NG: expected=$expected actual=$actual" }
```

`OK:` と表示されれば一致しています。

## Mac 版のインストール

1. `AstroFrame-<version>-macos-arm64.dmg` をダウンロードします。
2. DMG を開き、`AstroFrame.app` を `Applications` フォルダへドラッグしてコピーします。

### 初回起動時の注意（Gatekeeper）

本アプリは ad-hoc 署名で配布しているため、初回起動時に警告が表示されます。一度起動を試みて警告を閉じたあと、**「システム設定」→「プライバシーとセキュリティ」→「このまま開く」** から許可してください（macOS Sequoia 以降は右クリック→「開く」が使えません）。

### Mac 版 SHA-256 チェックサム確認

```bash
shasum -a 256 -c AstroFrame-<version>-macos-arm64.dmg.sha256
```

`AstroFrame-<version>-macos-arm64.dmg: OK` と表示されれば一致しています。
````

## 4. Windows 実機での確認チェックリスト

1. `./packaging/build-installer.ps1` で Core 自己テスト → publish → `.ico` 生成 → NSIS 生成 → `.sha256` 生成まで通ること。
2. 生成した `AstroFrame-<version>-windows-x64-setup.exe` を別 PC（.NET / Windows App SDK 未導入環境）で実行し、SmartScreen「詳細情報」→「実行」で日本語ウィザードが起動すること。
3. 管理者権限なしのユーザーで `%LocalAppData%\Programs\AstroFrame` へ導入でき、スタートメニューおよび選択時デスクトップショートカットから起動できること。
4. コントロールパネル／「設定 → アプリ → インストールされているアプリ」に表示名・バージョン・発行者 `Tatsuki` が表示されること。
5. 設定画面「端末情報」のデータ保存先が `%LocalAppData%\AstroFrameWindows` であること。
6. SwitchBot / Google カレンダーの認証情報が平文ではなく `%LocalAppData%\AstroFrameWindows\secrets.dpapi` に保存され、アプリ再起動後も復元されること。
7. スタートアップ起動の ON/OFF で `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` の `AstroFrameWindows` が追加・削除され、Windows 再サインイン後に自動起動すること。
8. 「現在地を取得」が成功すること、および Windows の位置情報設定を OFF にした際にクラッシュせず手入力案内が表示されること。
9. 同版または新版の上書きインストールで旧ファイルが整理され、設定・履歴・`secrets.dpapi`・スタートアップ登録が保持されること。
10. アンインストールで本体・ショートカット・アンインストール情報・スタートアップ登録が削除され、`%LocalAppData%\AstroFrameWindows` のユーザーデータは保持されること。
11. `packaging/build-msix.ps1`（`-Platform x64` / `-Platform ARM64`）および `packaging/build-store-package.ps1`（既定 `x64|ARM64` バンドル / 単一指定 `-Platform x64`）による MSIX ビルド経路が動作すること。
12. **【未検証】ARM64 実機（Windows 11 ARM64）での確認**: `AstroFrame-<version>-windows-arm64-setup.exe` のインストール・起動・7 画面表示・外部通信・DPAPI 認証情報保存・位置情報取得・上書き更新・アンインストールがネイティブ動作すること。また、CI の `windows-11-arm` ランナーで NSIS 導入からインストーラー生成・artifact アップロードまで通ること。
