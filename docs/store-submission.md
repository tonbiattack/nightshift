# Microsoft Store 提出手順

> ステータス: **公開済み**（2027-01-02、v0.1.2.0、Store ID `9P51M2L3ZBR0`、https://apps.microsoft.com/detail/9P51M2L3ZBR0 ）。このドキュメントは今後の更新提出のための手順書として残しています。

このドキュメントは、Nightshift の Microsoft Store 提出作業を任されたエージェント（Muse / 水君）向けの手順書です。ここに書かれた値をそのまま Partner Center に入力してください。実際の提出・公開は Muse が行います。

## 0. 前提

| 項目 | 値 |
| --- | --- |
| Partner Center アカウント | `tonbiattack` |
| アプリ名 | `Nightshift by tonbiattack`（予約済み） |
| Store ID | `9P51M2L3ZBR0` |
| Package Identity Name | `tonbiattack.Nightshiftbytonbiattack` |
| Publisher | `CN=2F14A66E-02DF-43E2-93E0-5C5900B38D2E` |
| Package Family Name | `tonbiattack.Nightshiftbytonbiattack_e28ksxe3fc9w4` |
| Publisher Display Name | `tonbiattack` |
| Version | `0.1.2.0` |
| 提出パッケージ | `artifacts/store/nightshift-0.1.2.0-win-x64.msixupload` |
| 対応 OS | Windows 11 x64（ビルド 22000 以上） |
| 価格 | 無料 |
| 提供地域 | すべての市場 |
| ネットワーク | なし（ローカル完結） |
| リポジトリ | https://github.com/tonbiattack/nightshift |
| 製品IDページ | https://partner.microsoft.com/ja-jp/dashboard/products/9P51M2L3ZBR0/identity |

> [!IMPORTANT]
> `Nightshift` は他の発行者が予約済みのため使用できず、代替名 `Nightshift by tonbiattack` で予約済みです。Publisher は `CN=2F14A66E-02DF-43E2-93E0-5C5900B38D2E` です（`CN=Tonbiattack` ではありません）。Identity Name も小文字始まりの `tonbiattack.Nightshiftbytonbiattack` です。Partner Center の予約後に表示される Identity と一致することを必ず確認してください。異なる場合は `scripts/build-msix.ps1` の `-IdentityName` / `-Publisher` で再ビルドします。

## 1. パッケージをビルドする

リポジトリのルートで次を実行します。

```powershell
pwsh -NoProfile -File scripts/build-msix.ps1 -Version 0.1.2.0
```

既定では次のファイルが生成されます。

- `artifacts/store/nightshift-0.1.2.0-win-x64.msix`
- `artifacts/store/nightshift-0.1.2.0-win-x64.msixupload`
- `artifacts/store/payload/`（MSIX に含めるファイル一式）

`makeappx.exe` は Windows SDK から自動検出します。見つからない場合は `-MakeAppxPath` で指定してください。

GitHub Actions の CI（`.github/workflows/ci.yml`）でも同じスクリプトを実行し、`nightshift-msix` artifact として `.msixupload` を保存します。`v*` タグの Release では zip と `.msixupload` の両方が添付されます。

## 2. パッケージを検証する

生成した MSIX の中身を確認します。

```powershell
Expand-Archive artifacts/store/nightshift-0.1.2.0-win-x64.msix -DestinationPath "$env:TEMP\nightshift-msix-check" -Force
Get-Content "$env:TEMP\nightshift-msix-check\AppxManifest.xml"
Get-ChildItem "$env:TEMP\nightshift-msix-check" -Recurse | Select-Object FullName, Length
```

確認する項目:

- `Identity Name` が `tonbiattack.Nightshiftbytonbiattack` である。
- `DisplayName`（`Properties/DisplayName` と `uap:VisualElements DisplayName`）が `Nightshift by tonbiattack` である。
- `Publisher` が `CN=2F14A66E-02DF-43E2-93E0-5C5900B38D2E` である。
- `Version` が 4 桁形式（`0.1.2.0`）である。
- `Executable` が `Nightshift.exe` で、payload に存在する。
- `Assets` の画像がすべて存在する。
- `runFullTrust` capability がある。`unvirtualizedResources` などの制限付き capability は含めない（Store 審査で却下されたため）。
- `TargetDeviceFamily` が `Windows.Desktop`、`MinVersion` が `10.0.22000.0` 以上である。

## 3. ローカルで動作確認する（loose registration）

Store に提出する前に、パッケージ版をローカルで起動して確認します。

> [!IMPORTANT]
> `C:\apps` 配下は Low Integrity Level のため、そこに置いた実行ファイルでは通知領域のトレイアイコンが登録されません。ローカル検証は `%TEMP%` や `C:\Users\<user>\apps` など Medium IL の場所で行ってください。Store からインストールされる MSIX は `WindowsApps` 配下なのでこの問題は発生しません。

> [!NOTE]
> Store 版では `unvirtualizedResources` を使用しない方針です。2026-12-30 の認定でこの制限付き capability が却下されたため、0.1.2.0 で削除しました。MSIX のレジストリ仮想化により `HKCU\Control Panel\NotifyIconSettings` への書き込みは Explorer に届かないため、Store 版のトレイアイコンは Windows 11 の既定どおりオーバーフロー領域に表示されます。ユーザーは必要に応じてオーバーフローから表示領域へドラッグできます。この制限は掲載文にも記載しています。

```powershell
$testDir = Join-Path $env:TEMP 'nightshift-store-test'
pwsh -NoProfile -File scripts/build-msix.ps1 `
  -Version 0.1.2.0 `
  -IdentityName tonbiattack.NightshiftStoreTest `
  -OutputDirectory $testDir

Add-AppxPackage -Register (Join-Path $testDir 'payload\AppxManifest.xml')
explorer.exe "shell:AppsFolder\tonbiattack.NightshiftStoreTest_e28ksxe3fc9w4!Nightshift"
```

確認する項目:

- 通知領域に Nightshift のアイコンが表示される。
- 右クリックメニューに「夜間モード / 通常モード / 画面を一時表示 (Ctrl+Alt+N) / 終了」が表示される（復旧は復旧が必要なときだけ表示）。
- 夜間モードを有効にすると、AC 電源でディスプレイのアイドル消灯が 10 秒になる。
- 操作中は画面が点いたままになり、10 秒の無操作で消灯する。
- `Ctrl+Alt+N` で 15 秒だけ画面が点灯する。
- 通常モードに戻すと、元の電源プランが復元される。
- 終了時に通常モードへ戻る。

テスト用パッケージの削除:

```powershell
Get-AppxPackage tonbiattack.NightshiftStoreTest | Remove-AppxPackage
Remove-Item -Recurse -Force (Join-Path $env:TEMP 'nightshift-store-test')
```

## 4. 署名（任意）

Microsoft Store への提出では、Partner Center がパッケージに署名するため、提出用の `.msixupload` に事前署名は不要です。サイドロードでテストする場合のみ、信頼された証明書で署名してください。

```powershell
# 例: 自己署名証明書を作成して CurrentUser\TrustedPeople に信頼させる
$cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject "CN=2F14A66E-02DF-43E2-93E0-5C5900B38D2E" -CertStoreLocation Cert:\CurrentUser\My
$pwd = ConvertTo-SecureString -String 'password' -Force -AsPlainText
Export-PfxCertificate -Cert $cert -FilePath "$env:TEMP\nightshift-test.pfx" -Password $pwd
Import-Certificate -FilePath "$env:TEMP\nightshift-test.cer" -CertStoreLocation Cert:\CurrentUser\TrustedPeople
```

署名には Windows SDK の `signtool.exe` を使用します。

```powershell
signtool sign /fd SHA256 /f "$env:TEMP\nightshift-test.pfx" /p password `
  artifacts/store/nightshift-0.1.2.0-win-x64.msix
```

## 5. Partner Center での提出

1. Partner Center にサインインし、Windows アプリの提出を開きます。
2. アプリ名は予約済みです（`Nightshift by tonbiattack`、Store ID `9P51M2L3ZBR0`、Identity `tonbiattack.Nightshiftbytonbiattack`）。
3. パッケージの Identity を確認します。
   - Name: `tonbiattack.Nightshiftbytonbiattack`
   - Publisher: `CN=2F14A66E-02DF-43E2-93E0-5C5900B38D2E`
   - Version: `0.1.2.0`
   - DisplayName: `Nightshift by tonbiattack`
4. `artifacts/store/nightshift-0.1.2.0-win-x64.msixupload` をアップロードします。
5. 掲載情報を入力します。`store/listing/ja-JP.md` と `store/listing/en-US.md` の内容をコピーします。「このバージョンの新機能（0.1.2）」も入力します。
6. スクリーンショットをアップロードします。
   - `store/screenshots/01-tray-menu.png`
   - `store/screenshots/02-tray-icon.png`
7. Store ロゴ（300x300）をアップロードします。
   - `store/Assets/StoreLogo-300x300.png`
8. プライバシーポリシー URL を設定します。
   - `https://github.com/tonbiattack/nightshift/blob/main/PRIVACY.md`
9. サポート URL を設定します。
   - `https://github.com/tonbiattack/nightshift/issues`
10. Web サイト URL を設定します。
    - `https://github.com/tonbiattack/nightshift`
11. 年齢区分を設定します（3 歳以上 / Everyone）。
12. 価格を「無料」、提供地域を「すべての市場」に設定します。
13. 認定テストを実行し、問題があれば修正して再提出します。WACK は管理者権限が必要なため、このリポジトリの検証では未実行です。

## 6. 提出前チェックリスト

- [ ] `store/AppxManifest.xml` の Identity / Publisher / Version が Partner Center の予約情報と一致している。
- [ ] `scripts/build-msix.ps1` で `.msix` と `.msixupload` が生成できる。
- [ ] MSIX の中身に `Nightshift.exe` と `Assets` が含まれている。
- [ ] `unvirtualizedResources` などの制限付き capability が含まれていない。
- [ ] パッケージ版を Medium IL の場所で起動し、トレイアイコンが表示される。
- [ ] 夜間モード / 通常モード / 一時表示 / 終了が動作する。
- [ ] 終了時に元の電源プランへ戻る。
- [ ] 管理者権限なしで動作する。
- [ ] ネットワーク通信がない。
- [ ] `PRIVACY.md` の URL が公開されている。
- [ ] スクリーンショットが 1920x1080 で、個人情報や第三者のコンテンツが写っていない。
- [ ] 掲載文（日本語 / 英語）が `store/listing/` と一致している。
- [ ] 年齢区分、価格、提供地域が設定されている。
- [ ] テスト用の loose registration パッケージを削除した。

## 7. 公開後の確認

- [x] Store ページが公開されたら、`README.md` の Microsoft Store 節を「公開中」に更新し、Store リンクを追加する（2027-01-02 完了）。
- [x] ポートフォリオ `tonbiattack/tonbiattack.github.io` の Nightshift エントリの入手導線を、Microsoft Store を第一、GitHub Releases を副次に更新する（2027-01-02 完了）。
- [x] `docs/verification.md` の「Partner Center への提出」行を更新する（2027-01-02 完了）。
- [x] AI-Context の会話記録に公開結果を追記する（2027-01-02 完了）。

### 公開結果（2027-01-02）

- Store ページ: https://apps.microsoft.com/detail/9P51M2L3ZBR0
- バージョン: 0.1.2.0（Submission 1、2027-01-02 公開）
- Partner Center の状態: 「Microsoft Store で取り扱い中」

## 8. 既知の注意点

- `C:\apps` 配下は Low IL のため、ローカル検証でトレイアイコンが表示されないことがあります。Medium IL の場所で検証してください。
- Store 版は `unvirtualizedResources` を使用しません（審査で却下されたため 0.1.2.0 で削除）。そのため Store 版のトレイアイコンはオーバーフロー領域に表示され、表示領域へ常時表示するにはユーザーが手動でドラッグする必要があります。
- Store 版にはトレイアプリのみが含まれます。CLI は GitHub Releases の zip で配布します。
- Modern Standby (S0 low power idle)、バッテリー駆動、ロック画面、組織ポリシー、Windows on ARM は未検証です。
- 実機検証の詳細は [docs/verification.md](verification.md) を参照してください。
