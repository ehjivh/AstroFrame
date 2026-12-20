# 作業記録（WORK_LOG）

## 実装範囲

Kindle 版 `astroframe`（v0.35.1）をベースに、.NET 11 / WinUI 3 / Win2D 構成で `/home/hatch/workspace/astroframe-windows-port/repo/` 配下に一式を新規作成した。

- **基盤ファイル**: `.gitignore`, `.gitattributes`（LF 固定）, `LICENSE`（MIT）, `AstroFrame.sln`
- **コアライブラリ（`src/AstroFrame.Core/`, `net11.0`, 外部 NuGet なし）**:
  - 天文計算（太陽・月・惑星7天体・太陽中心8惑星・出没・南中・薄明・二十四節気・旧暦概算・閏月）
  - 星図データ `Data/stardata.json`（`astroframe_stardata.lua` から 1:1 変換: 恒星 794、線分 768、星座名 88、明るい星 100）
  - 観望スコア採点、主な流星群 11 群、季節別観望天体チートシート
  - TLE 軌道近似（Kepler＋J2 永年項、SGP4 ではない）と ISS 可視通過／人工衛星抽出
  - 地点プロファイル 10 地点＋手動座標オーバーライド、設定モデル
  - 画面遷移・時間帯自動切替・深夜減光オーバーレイ・祝日計算・プレイリスト・リリース JSON 解釈・新規警報検出
  - 気象庁防災 JSON（予報・週間・令和 8 年形式警報マージ）パーサー
  - Google カレンダー iCal（RRULE / EXDATE）パーサー
  - 航空機フィルタ（adsb.fi / adsbdb.com）と永続キャッシュ
  - SwitchBot API v1.1 署名・応答解釈・気温履歴 CSV、電池履歴 CSV・放電速度計算
- **自己テスト（`tests/AstroFrame.Core.Tests/`, `net11.0`, 外部 NuGet なし）**:
  - 天文既知値、星図整合性、観望スコア、流星群、地点・設定往復、自動切替境界、日本の祝日、バージョン比較、気象庁 JSON、iCal 繰り返し、TLE、航空機フィルタ、SwitchBot 署名、電池履歴、プレイリストを検証するコンソールランナー
- **WinUI 3 アプリ（`src/AstroFrame.App/`, `net11.0-windows10.0.19041.0`, 単一プロジェクト MSIX）**:
  - 参照パッケージ: `Microsoft.WindowsAppSDK` `1.8.*`、`Microsoft.Graphics.Win2D` `1.4.*`、`Microsoft.Windows.SDK.BuildTools` `10.0.*`
  - サービス群（LocalState、PasswordVault、電源状態／スリープ抑止、スタートアップタスク、外部通信キャッシュ、写真スキャン、端末情報、状態管理コントローラー）
  - Win2D 描画（月相、アナログ時計、天気アイコン、今の空／黄道図／太陽系、電池履歴・気温履歴グラフ）
  - 7 画面（ホーム／カレンダー／時計／天文／天気／星図／設定）＋フルスクリーン＋減光オーバーレイ＋焼き付き防止微小シフト
- **パッケージング・CI・ドキュメント**:
  - `packaging/ensure-assets.ps1`、`packaging/build-msix.ps1`
  - `.github/workflows/build.yml`（`windows-latest`、`setup-dotnet` `11.0.x`、テスト実行、プレースホルダ画像生成、自己署名 MSIX、成果物アップロード、タグ `v*` Release 添付）
  - `README.md`, `NOTICE.md`, `docs/SPEC-WINDOWS.md`, `docs/INSTALL.md`, `docs/WORK_LOG.md`

## Linux 上で検証したこと

- 全テキストファイルが UTF-8 かつ LF 改行（CR なし）であり、バイナリファイルを含まないこと
- 個人情報・正確な自宅座標・認証情報（トークン／シークレット／非公開 URL）が含まれていないこと
- 全 `.xaml` / `.xml` / `.csproj` / `.appxmanifest` / `.manifest` / `.pubxml` の XML 整形式
- 各 XAML の `x:Class` およびイベントハンドラ名が対応する `.xaml.cs` に定義されていること
- `stardata.json` の JSON 妥当性、件数、全インデックス・星座略符の範囲チェック（元データ側の略符表記揺れ `Cvn` → `CVn`、`Tra` → `TrA` の 4 線分を正規化して解消済み）
- `AstroFrame.sln` のプロジェクト参照パスと TFM（`net11.0` / `net11.0-windows10.0.19041.0`）および `build.yml` の `11.0.x` 指定
- 全 `.cs` ファイルの波括弧バランス確認

## 検証できていないこと（Windows 実機 / GitHub Actions で確認が必要）

作業環境（Linux）に `dotnet` および Windows SDK が無いため、以下は未検証である。

- `AstroFrame.Core` および `AstroFrame.Core.Tests` のコンパイル・自己テスト実行
- `AstroFrame.App`（WinUI 3 / Win2D）の NuGet 復元（特に .NET 11 と `Microsoft.WindowsAppSDK` `1.8.*` / `Microsoft.Graphics.Win2D` `1.4.*` の組み合わせ）および XAML コンパイル
- `packaging/ensure-assets.ps1` と `packaging/build-msix.ps1` の PowerShell 実行
- MSIX パッケージ生成・自己署名・`signtool.exe` 署名・Windows 実機へのインストールとアンインストール
- 実機での全 7 画面表示、フォント・レイアウト崩れ、減光オーバーレイ、焼き付き防止シフト、フルスクリーン切替、スタートアップタスク動作
- 外部 API（気象庁、CelesTrak、adsb.fi / adsbdb.com、SwitchBot、Google カレンダー、GitHub Releases）の実通信
- ノート PC での電池履歴記録と放電速度計測、およびデスクトップ機での「電池なし」表示
