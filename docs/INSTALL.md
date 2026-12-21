# インストール・アンインストール手順

## 必要な環境

- Windows 10 バージョン 1809（ビルド 17763）以降
- x64 / ARM64 環境（**ARM64 版は実機未検証**）
- GitHub Releases のインストーラー exe 版は自己完結型のため、.NET ランタイムの事前導入や証明書の信頼登録は不要（ただし未署名のため初回のみ SmartScreen 警告が表示される）
- 自己署名 MSIX 版は、インストール前に公開鍵証明書（`.cer`）を信頼登録する必要がある

## インストーラー exe 版（GitHub Releases）の導入・削除

### インストール手順

1. GitHub Releases から環境に合った 2 ファイルをダウンロードし、同じフォルダに保存する。
   - **x64（Intel / AMD PC）**:
     - `AstroFrame-<version>-windows-x64-setup.exe`
     - `AstroFrame-<version>-windows-x64-setup.exe.sha256`
   - **ARM64（Windows on ARM PC・実機未検証）**:
     - `AstroFrame-<version>-windows-arm64-setup.exe`
     - `AstroFrame-<version>-windows-arm64-setup.exe.sha256`
2. 必要に応じて PowerShell で SHA-256 チェックサムが一致することを確認する（ARM64 版はファイル名を `windows-arm64-setup.exe` に読み替える）。

   ```powershell
   $f = ".\AstroFrame-<version>-windows-x64-setup.exe"
   $expected = ((Get-Content "$f.sha256" -Raw).Trim() -split '\s+')[0].ToLowerInvariant()
   $actual = (Get-FileHash $f -Algorithm SHA256).Hash.ToLowerInvariant()
   if ($actual -eq $expected) { "OK: $actual" } else { "NG: expected=$expected actual=$actual" }
   ```

3. ダウンロードしたインストーラー（`AstroFrame-<version>-windows-x64-setup.exe` または `AstroFrame-<version>-windows-arm64-setup.exe`）を実行する。
   - 本インストーラーは未署名のため、初回実行時に **Windows Defender SmartScreen** の警告（「Windows によって PC が保護されました」）が表示される。
   - 警告画面の **「詳細情報」** → **「実行」** の順にクリックして続行する。
4. 日本語ウィザードの案内に従ってインストールする。
   - 既定のインストール先はユーザー単位（`%LocalAppData%\Programs\AstroFrame`）で、管理者権限は不要である。
   - スタートメニューにショートカットが作成される。デスクトップのショートカットはインストール時に選択できる。
5. 更新時は、新しいバージョンのインストーラーをそのまま上書き実行する。旧配布ファイルは整理され、設定・履歴・認証情報・スタートアップ登録は保持される。

### アンインストールとデータの扱い（インストーラー exe 版）

1. Windows の「設定」→「アプリ」→「インストールされているアプリ」（またはコントロールパネルの「プログラムと機能」）から「AstroFrame for Windows」を選び、「アンインストール」を実行する。
   - アプリ本体・ショートカット・アンインストール情報・スタートアップ登録（`HKCU\Software\Microsoft\Windows\CurrentVersion\Run` の `AstroFrameWindows`）が削除される。
2. 次のデータはアンインストール後も保持されるため、完全に削除したい場合は手動で削除する。
   - **設定・キャッシュ・履歴・ログ・認証情報**: `%LocalAppData%\AstroFrameWindows\`（暗号化済み認証情報ファイル `secrets.dpapi` を含む）
   - **写真フォルダ**: ユーザーが指定した外部フォルダ（アプリ側からは削除しない）

## MSIX 版と証明書の Identity について

`src/AstroFrame.App/Package.appxmanifest` の定義は次のとおりである。

- `Identity Name`: `Tatsuki.AstroFrameforWindows`
- `Publisher`: `CN=6FF133DD-3322-4764-A9BC-3AC5510DAB0D`

MSIX 署名に使う証明書の **Subject** は、この `Publisher`（`CN=6FF133DD-3322-4764-A9BC-3AC5510DAB0D`）と完全に一致していなければならない。一致しない場合、インストール時に署名エラーとなる。

## インストール手順（GitHub Releases / CI 成果物の場合）

成果物には `.msix`、`.cer`（公開鍵のみ）、本手順書が含まれる。

1. **公開鍵証明書（`.cer`）を信頼登録する**
   - 管理者権限で PowerShell を開き、次を実行する（または `.cer` をダブルクリックして「証明書のインストール」→「ローカル コンピューター」→「信頼されたルート証明機関」へ配置する）。

   ```powershell
   Import-Certificate -FilePath .\AstroFrameWindows.cer -CertStoreLocation Cert:\LocalMachine\Root
   ```

2. **MSIX をインストールする**
   - `.msix` ファイルをダブルクリックして「インストール」を押すか、PowerShell で次を実行する。

   ```powershell
   Add-AppxPackage -Path .\AstroFrame.App_*.msix
   ```

## ローカルで自己署名証明書を作ってビルドする手順

Windows 上に .NET 11 SDK が入っている場合、次を実行するとプレースホルダ画像生成→コア自己テスト→MSIX ビルド→自己署名証明書の生成と署名まで一括で行える。

```powershell
# x64
./packaging/build-msix.ps1 -Configuration Release -Platform x64 -CreateSelfSignedCert

# ARM64（実機未検証）
./packaging/build-msix.ps1 -Configuration Release -Platform ARM64 -CreateSelfSignedCert

# Microsoft Store 提出用（既定: x64|ARM64 バンドル、単一指定も可）
./packaging/build-store-package.ps1
```

生成物は `dist/` 配下に出力される。`AstroFrameWindows.pfx`（秘密鍵）は絶対にリポジトリへコミット・配布しないこと。配布時は `.msix` と公開鍵 `AstroFrameWindows.cer` のみを使う。

## 自己署名についての注意

- 自己署名証明書で署名された MSIX は、Windows が発行元を自動では信頼しない。信頼登録できるのは内容を確認した自分の端末・身内に限ること。
- 証明書の信頼登録はセキュリティ上の重要操作であるため、不要になった場合は `certlm.msc`（ローカル コンピューターの証明書）→「信頼されたルート証明機関」から対象証明書を削除すること。

## 配布形態の違い

| 項目 | インストーラー exe（GitHub Releases） | 自己署名 MSIX | Microsoft Store 配布（予定） |
|---|---|---|---|
| 対象アーキテクチャ | x64 / ARM64（ARM64 実機未検証） | x64 / ARM64（ARM64 実機未検証） | `x64\|ARM64` バンドル（ARM64 実機未検証） |
| 管理者権限 | 不要（ユーザー単位インストール） | 初回証明書登録に必要 | 不要 |
| 証明書の信頼登録 | 不要 | 初回のみ手動登録が必要 | 不要（Store 側で署名） |
| 初回起動時の警告 | SmartScreen（「詳細情報」→「実行」） | 証明書未信頼時は導入不可 | なし |
| 更新方法 | GitHub Releases から上書き実行 | GitHub Releases から手動再導入 | Store 経由の自動更新 |
| 認証情報の保存 | DPAPI 暗号化ファイル（`secrets.dpapi`） | PasswordVault | PasswordVault |
| スタートアップ起動 | `HKCU\...\Run` レジストリ | StartupTask | StartupTask |
| 審査・登録 | 不要 | 不要 | Partner Center 登録と審査が必要 |

## アンインストールと設定データの扱い（MSIX 版）

1. Windows の「設定」→「アプリ」→「インストールされているアプリ」から「AstroFrame for Windows」を選び、「アンインストール」を実行する。
2. **設定・キャッシュ・履歴データの扱い**:
   - アプリの **LocalState**（設定 `settings.json`、天気／TLE／カレンダーのキャッシュ、電池・気温履歴 CSV、ログ）は、MSIX アンインストール時に **Windows によって削除される**。
   - **同じパッケージの更新（上書きインストール）時**は LocalState は保持され消えない。
   - **PasswordVault**（SwitchBot トークン／シークレット、Google カレンダー非公開 URL）はアンインストール時に環境により残る場合がある。完全に削除したい場合は Windows の「資格情報マネージャー」→「Windows 資格情報」から `AstroFrame.SwitchBot` / `AstroFrame.GoogleCalendar` を削除する。
   - **写真フォルダ**はユーザーが指定した外部フォルダであり、アンインストールしても削除されない。
