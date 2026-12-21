# Microsoft Store 提出チェックリスト

AstroFrame for Windows を Microsoft Store へ提出するための作業一覧である。
自己署名 MSIX は実機検証・身内配布用、Store 版は一般配布用として分ける。

## 0. 前提と方針

- [x] 実機（Windows 11 / x64）で自己署名版のインストール・起動・7画面表示を確認する
- [ ] 実機（Windows 11 / ARM64）で自己署名版／インストーラー版のインストール・起動・7画面表示を確認する（**ARM64 実機未検証**）
- [x] 外部 API（気象庁・CelesTrak・adsb.fi / adsbdb.com・SwitchBot・Google カレンダー・GitHub Releases）の実通信を確認する
- [x] 発行名義を決める（個人開発者として登録済み）
- [x] アプリ名を決める（「AstroFrame for Windows」）
- [x] 価格を決める（無料アプリ）
- [x] 対応言語を決める（初回提出は日本語のみ。英語化は画面の多言語化とセットで後段）

## 1. 開発者アカウント

- [x] storedeveloper.microsoft.com から新しい登録経路で開始する（旧経路では登録料表示が出る場合がある）
- [x] 個人開発者として登録し、本人確認書類とセルフィーによる身元確認を完了する
- [x] Partner Center のダッシュボードへ入れることを確認する
- [x] 発行者表示名（Publisher display name）を確定・設定する
- [ ] 税務・支払い情報は、無料アプリのみなら当面不要かを確認する（有料化する場合に必要）

## 2. アプリ名の予約とパッケージ ID

- [x] Partner Center で「新しい製品」→「MSIX または PWA アプリ」を選び、アプリ名「AstroFrame for Windows」を予約する
- [x] 発行される Identity 値（Package/Identity/Name、Package/Identity/Publisher、Package/Properties/PublisherDisplayName）を控える（受領済み・マニフェスト反映済み）
- [x] `src/AstroFrame.App/Package.appxmanifest` の Identity / Publisher / PublisherDisplayName を Store 発行値へ差し替える
  - Store 発行値（受領済み）: Name `Tatsuki.AstroFrameforWindows` / Publisher `CN=6FF133DD-3322-4764-A9BC-3AC5510DAB0D` / PublisherDisplayName `Tatsuki` / Store ID `9NL695MW2M41`
  - 自己署名版の証明書 Subject も同じ Publisher 値に合わせ、パッケージ ID を一致させる
- [x] バージョン番号の付け方を決める（初回は `1.0.0.0`。4桁目はStore予約で0、以後は3桁目までで増やす）

## 3. Store 用パッケージのビルド

- [x] Store 提出用パッケージ（.msixupload）を生成するビルド手順を用意する（`packaging/build-store-package.ps1`）
  - Store 提出分は未署名でアップロードし、署名は Store 側が行う
  - 自己署名版の `packaging/build-msix.ps1` とは分ける
  - 既定で `x64|ARM64` バンドル（`-p:AppxBundlePlatforms="x64|ARM64"`）を生成し、単一プラットフォーム（`-Platform x64` / `-Platform ARM64`）指定も可能とする
- [ ] `x64|ARM64` バンドルのビルド動作と ARM64 実機動作を確認する（.NET 11 SDK でのバンドルビルド・WACK・ARM64 実機ともに未検証。ARM64 未確認のうちに先行提出する場合は `-Platform x64` で単一パッケージを生成する）
- [x] Windows App SDK / .NET の自己完結型同梱を続けるか、依存型へ切り替えて容量を減らすか決める（初回は自己完結型を維持。artifactは約92.5MB）
- [ ] Windows App Certification Kit（WACK）でローカル検証し、指摘を解消する（正式アイコン配置と位置情報宣言追加後の最新MSIXで再実行する）
- [ ] クリーンな環境（または新規ユーザー）でインストール→初回起動→アンインストールを確認する

## 4. 機能・権限の申告

マニフェストで宣言している機能と、その用途説明を用意する。

- [x] `internetClient`: 気象庁の天気・警報、CelesTrak の TLE、航空機情報、SwitchBot、Google カレンダー、更新確認の取得
- [x] `picturesLibrary`: ホーム画面の写真表示（利用者が指定したフォルダ）
- [x] `runFullTrust`（制限付き）: WinUI 3 デスクトップアプリとして動作するため。提出メモに用途を明記する
- [x] スタートアップタスク（既定 OFF）: 利用者が設定で有効化した場合のみ、サインイン時に起動する
- [x] `location`（デバイス機能）: 利用者が設定画面の「現在地を取得」ボタンを押したときだけ現在地を 1 回取得する（常時取得・バックグラウンド追跡はしない）。取得した座標は利用者の確認・編集後にカスタム地点として PC 内へ保存する
- [x] 認証情報（SwitchBot トークン／シークレット、Google カレンダー非公開 URL）は OS の資格情報ストア（PasswordVault、UI 上は「このPCに保存」と表記）に保存し、バックアップ JSON には含めない。外部へ送信するのは各サービスの API 通信時のみであることを明記する

## 5. プライバシーポリシー

外部通信があるため、公開 URL でのプライバシーポリシー提示が必要になる見込みである。

- [x] プライバシーポリシーを作成し、公開 URL（GitHub Pages）へ置く: https://ehjivh.github.io/Windows-Astroframe/PRIVACY.html
- [x] 記載項目:
  - 取得する情報（地点設定、カスタム地点、写真フォルダのパス、SwitchBot 認証情報、Google カレンダー URL、電池・気温履歴）
  - 保存場所（端末内 LocalState と PasswordVault。開発者のサーバーへは送信しない）
  - 通信先の一覧（気象庁、CelesTrak、adsb.fi、adsbdb.com、SwitchBot、Google、GitHub）と各通信の目的
  - 利用者が設定で ON にした場合のみ通信する機能（SwitchBot、Google カレンダー、飛行機レイヤー）の明示
  - アンインストール時のデータ削除範囲
  - 問い合わせ先
- [ ] Partner Center のプライバシーポリシー URL 欄へ登録する（上記 URL）

## 6. ストア掲載情報

- [x] 説明文（日本語）: 概要、主な画面（ホーム／カレンダー／時計／天文／天気／星図／設定）、対象利用者、注意点
- [x] 説明文（英語）: 初回提出では用意しない（日本語のみ）
- [x] スクリーンショット: 実機6画面（ホーム／カレンダー／時計／天文／天気／星図）を1920×1080へ統一して用意済み。個人情報・予定の実名は写っていない
- [x] ストア用アイコン・ロゴ画像（正式素材）: 本人提示の元画像から生成し、`src/AstroFrame.App/Assets/` と `docs/store-assets/`（300×300、1080×1080、2160×2160）へ配置済み
- [ ] カテゴリを選ぶ（第一候補は「天気」。Partner Centerで最終確定する）
- [ ] 年齢区分（IARC 質問票）へ回答する（位置情報は操作時に取得してPC内へ保存するのみで、他者へ共有しない点を区別して回答する）
- [x] 対応デバイス・システム要件を記載する（Windows 10 1809 以降、x64。`docs/STORE-LISTING.md` に記載済み。ARM64 をバンドル提出する際は実機確認後に `docs/STORE-LISTING.md` へ ARM64 を追記する）
- [ ] サポート連絡先をPartner Centerへ登録する（GitHubリポジトリのIssue。個人メールアドレスは公開しない）
- [x] ライセンス・出典表記: 気象庁データ（予報区カタログ含む）、CelesTrak、adsb.fi、adsbdb.com、国立天文台、Astro Commons、HYG Database等の出典と利用条件を README / NOTICE と整合させた

## 7. 審査提出

- [ ] 提出メモ（Notes for certification）を書く
  - アプリの目的と主要画面の操作手順
  - 外部連携は設定 ON 時のみで、未設定でも主要機能が動くこと
  - SwitchBot / Google カレンダーは利用者自身の認証情報が必要で、審査用アカウントは不要であること
  - スタートアップタスクは既定 OFF であること
- [ ] パッケージ、掲載情報、年齢区分、プライバシーポリシーをそろえて提出する
- [ ] 審査結果を確認し、指摘があれば修正して再提出する
- [ ] 公開後、Store の製品ページ URL を README へ記載する

## 8. 公開後の運用

- [ ] 更新は Store 経由の自動更新に任せ、自己署名版は検証用として分ける
- [ ] アプリ内の「アップデート確認」（GitHub Releases 参照）は、Store 版では不要または案内先を Store へ変えるか検討する
- [ ] クラッシュ・レビューへの対応方針を決める
- [ ] バージョン履歴（CHANGELOG）を整備する

## 未決定事項

- 英語説明文の要否（初回提出後）
- Store 初回提出を ARM64 実機検証後の `x64|ARM64` バンドルで行うか、先行して `-Platform x64` 単一パッケージで提出するか（ARM64 実機未検証）
- 自己完結型同梱の継続可否（初回提出後。容量とインストール容易さの兼ね合い）

## 初回提出の方針

- パッケージバージョンは `1.0.0.0` とする（1桁目は0不可、4桁目はStore予約で0）。以後は3桁目までで増やす。
- 対応言語は日本語のみで初回提出する。英語化は画面の多言語化とセットで後段とする。
- `packaging/build-store-package.ps1` は既定で `x64|ARM64` バンドルを生成する（`-Platform x64` による単一パッケージ生成も可能）。ただし ARM64 版は実機未検証のため、バンドル提出前にビルド・WACK・ARM64 実機確認を実施する。
- 自己完結型同梱（約89MB）は初回提出では現行構成のまま維持する。
- カテゴリは「天気」を第一候補とする。
- スクリーンショットはPNG・1366×768以上を4枚以上、1:1タイルアイコンは300×300 PNGを用意する（いずれも用意済み）。
- 著作権と商標の情報は `© 2026 Tatsuki Yonezawa. All rights reserved.`、開発元は発行者表示名とそろえて `Tatsuki` とする。
- Partner Centerのプロパティでは個人情報へのアクセスを「はい」とし、プライバシーポリシーURLを登録する。位置情報は操作時1回のみ取得し、常時取得・追跡・他者共有はしない。
