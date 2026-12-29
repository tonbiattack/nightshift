# Microsoft Store 提出手順

このドキュメントは、Nightshift を Microsoft Store に提出するための準備物と手順をまとめたものです。実際の Partner Center への提出・公開は別エージェントが行います。

## 準備済みのファイル

| パス | 内容 |
| --- | --- |
| `store/AppxManifest.xml` | MSIX のマニフェスト（Identity: `Tonbiattack.Nightshift`、Publisher: `CN=Tonbiattack`、Version: `0.1.0.0`、x64） |
| `store/Assets/` | Store 用のロゴ・タイル・スプラッシュ画像 |
| `store/listing/ja-JP.md` | 日本語の Store 掲載文 |
| `store/listing/en-US.md` | 英語の Store 掲載文 |
| `store/screenshots/01-tray-menu.png` | トレイメニューのスクリーンショット（1920x1080） |
| `store/screenshots/02-tray-icon.png` | 通知領域に常駐することを示すスクリーンショット（1920x1080） |
| `PRIVACY.md` | プライバシーポリシー（日英） |
| `scripts/build-msix.ps1` | MSIX / `.msixupload` を生成するスクリプト |
| `scripts/generate-store-assets.ps1` | Store アセットを生成するスクリプト |

## 1. パッケージをビルドする

リポジトリのルートで次を実行します。

```powershell
pwsh -NoProfile -File scripts/build-msix.ps1 -Version 0.1.0.0
```

既定では次のファイルが生成されます。

- `artifacts/store/nightshift-0.1.0.0-win-x64.msix`
- `artifacts/store/nightshift-0.1.0.0-win-x64.msixupload`
- `artifacts/store/payload/`（MSIX に含めるファイル一式）

`makeappx.exe` は Windows SDK から自動検出します。見つからない場合は `-MakeAppxPath` で指定してください。

GitHub Actions の CI（`.github/workflows/ci.yml`）でも同じスクリプトを実行し、`nightshift-msix` artifact として `.msixupload` を保存します。`v*` タグの Release では zip と `.msixupload` の両方が添付されます。

Identity や Publisher を変えてテスト用パッケージを作る場合:

```powershell
pwsh -NoProfile -File scripts/build-msix.ps1 `
  -Version 0.1.0.0 `
  -IdentityName Tonbiattack.NightshiftStoreTest `
  -OutputDirectory "$env:TEMP\nightshift-store-test"
```

## 2. パッケージを検証する

生成した MSIX の中身を確認します。

```powershell
Expand-Archive artifacts/store/nightshift-0.1.0.0-win-x64.msix -DestinationPath "$env:TEMP\nightshift-msix-check" -Force
Get-Content "$env:TEMP\nightshift-msix-check\AppxManifest.xml"
Get-ChildItem "$env:TEMP\nightshift-msix-check" -Recurse | Select-Object FullName, Length
```

確認する項目:

- `Identity Name` が Partner Center で予約した名前に一致する。
- `Publisher` が Partner Center のアカウント情報と一致する。
- `Version` が 4 桁形式（`0.1.0.0`）である。
- `Executable` が `Nightshift.exe` で、payload に存在する。
- `Assets` の画像がすべて存在する。
- `runFullTrust`  capability がある。
- `TargetDeviceFamily` が `Windows.Desktop`、`MinVersion` が `10.0.22000.0` 以上である。

## 3. ローカルで動作確認する（loose registration）

Store に提出する前に、パッケージ版をローカルで起動して確認します。

> [!IMPORTANT]
> `C:\apps` 配下は Low Integrity Level のため、そこに置いた実行ファイルでは通知領域のトレイアイコンが登録されません。ローカル検証は `%TEMP%` や `C:\Users\<user>\apps` など Medium IL の場所で行ってください。Store からインストールされる MSIX は `WindowsApps` 配下なのでこの問題は発生しません。

```powershell
$testDir = Join-Path $env:TEMP 'nightshift-store-test'
pwsh -NoProfile -File scripts/build-msix.ps1 `
  -Version 0.1.0.0 `
  -IdentityName Tonbiattack.NightshiftStoreTest `
  -OutputDirectory $testDir

Add-AppxPackage -Register (Join-Path $testDir 'payload\AppxManifest.xml')
explorer.exe "shell:AppsFolder\Tonbiattack.NightshiftStoreTest_sbagk81ekggrc!Nightshift"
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
Get-AppxPackage Tonbiattack.NightshiftStoreTest | Remove-AppxPackage
Remove-Item -Recurse -Force (Join-Path $env:TEMP 'nightshift-store-test')
```

## 4. 署名（任意）

Microsoft Store への提出では、Partner Center がパッケージに署名するため、提出用の `.msixupload` に事前署名は不要です。サイドロードでテストする場合のみ、信頼された証明書で署名してください。

```powershell
# 例: 自己署名証明書を作成して CurrentUser\TrustedPeople に信頼させる
$cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject "CN=Tonbiattack" -CertStoreLocation Cert:\CurrentUser\My
$pwd = ConvertTo-SecureString -String 'password' -Force -AsPlainText
Export-PfxCertificate -Cert $cert -FilePath "$env:TEMP\nightshift-test.pfx" -Password $pwd
Import-Certificate -FilePath "$env:TEMP\nightshift-test.cer" -CertStoreLocation Cert:\CurrentUser\TrustedPeople
```

署名には Windows SDK の `signtool.exe` を使用します。

```powershell
signtool sign /fd SHA256 /f "$env:TEMP\nightshift-test.pfx" /p password `
  artifacts/store/nightshift-0.1.0.0-win-x64.msix
```

## 5. Partner Center での提出

1. Partner Center にサインインし、Windows アプリの新しい提出を作成します。
2. アプリ名 `Nightshift` を予約します。
3. パッケージの Identity を確認します。
   - Name: `Tonbiattack.Nightshift`
   - Publisher: `CN=Tonbiattack`
   - Version: `0.1.0.0`
4. `artifacts/store/nightshift-0.1.0.0-win-x64.msixupload` をアップロードします。
5. 掲載情報を入力します。`store/listing/ja-JP.md` と `store/listing/en-US.md` の内容をコピーします。
6. スクリーンショットをアップロードします。
   - `store/screenshots/01-tray-menu.png`
   - `store/screenshots/02-tray-icon.png`
7. プライバシーポリシー URL を設定します。
   - `https://github.com/tonbiattack/nightshift/blob/main/PRIVACY.md`
8. サポート URL を設定します。
   - `https://github.com/tonbiattack/nightshift/issues`
9. 年齢区分を設定します（3 歳以上 / Everyone）。
10. 価格を「無料」、提供地域を「すべての市場」に設定します。
11. 認定テストを実行し、問題があれば修正して再提出します。

## 6. 提出前チェックリスト

- [ ] `store/AppxManifest.xml` の Identity / Publisher / Version が Partner Center の予約情報と一致している。
- [ ] `scripts/build-msix.ps1` で `.msix` と `.msixupload` が生成できる。
- [ ] MSIX の中身に `Nightshift.exe` と `Assets` が含まれている。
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

## 7. 既知の注意点

- `C:\apps` 配下は Low IL のため、ローカル検証でトレイアイコンが表示されないことがあります。Medium IL の場所で検証してください。
- Store 版にはトレイアプリのみが含まれます。CLI は GitHub Releases の zip で配布します。
- Modern Standby (S0 low power idle)、バッテリー駆動、ロック画面、組織ポリシー、Windows on ARM は未検証です。
- 実機検証の詳細は [docs/verification.md](verification.md) を参照してください。
