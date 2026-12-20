# インストール・アンインストール手順

## 必要な環境

- Windows 10 バージョン 1809（ビルド 17763）以降
- x64 環境（arm64 は将来候補）
- 自己署名証明書を使うため、インストール前に公開鍵証明書（`.cer`）を信頼登録する必要がある

## MSIX と証明書の Identity について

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
./packaging/build-msix.ps1 -Configuration Release -Platform x64 -CreateSelfSignedCert
```

生成物は `dist/` 配下に出力される。`AstroFrameWindows.pfx`（秘密鍵）は絶対にリポジトリへコミット・配布しないこと。配布時は `.msix` と公開鍵 `AstroFrameWindows.cer` のみを使う。

## 自己署名についての注意

- 自己署名証明書で署名された MSIX は、Windows が発行元を自動では信頼しない。信頼登録できるのは内容を確認した自分の端末・身内に限ること。
- 証明書の信頼登録はセキュリティ上の重要操作であるため、不要になった場合は `certlm.msc`（ローカル コンピューターの証明書）→「信頼されたルート証明機関」から対象証明書を削除すること。

## Microsoft Store 配布との違い（将来候補）

| 項目 | 自己署名 MSIX（現在） | Microsoft Store 配布（将来候補） |
|---|---|---|
| 証明書の信頼登録 | 初回のみ手動登録が必要 | 不要（Store 側で署名） |
| 更新方法 | GitHub Releases から手動再導入 | Store 経由の自動更新 |
| 審査・登録 | 不要 | Partner Center 登録と審査が必要 |

## アンインストールと設定データの扱い

1. Windows の「設定」→「アプリ」→「インストールされているアプリ」から「AstroFrame for Windows」を選び、「アンインストール」を実行する。
2. **設定・キャッシュ・履歴データの扱い**:
   - アプリの **LocalState**（設定 `settings.json`、天気／TLE／カレンダーのキャッシュ、電池・気温履歴 CSV、ログ）は、MSIX アンインストール時に **Windows によって削除される**。
   - **同じパッケージの更新（上書きインストール）時**は LocalState は保持され消えない。
   - **PasswordVault**（SwitchBot トークン／シークレット、Google カレンダー非公開 URL）はアンインストール時に環境により残る場合がある。完全に削除したい場合は Windows の「資格情報マネージャー」→「Windows 資格情報」から `AstroFrame.SwitchBot` / `AstroFrame.GoogleCalendar` を削除する。
   - **写真フォルダ**はユーザーが指定した外部フォルダであり、アンインストールしても削除されない。
