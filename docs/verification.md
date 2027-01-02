# Nightshift 実機検証結果と再現手順

記録日: 2026-12-29
検証端末: Windows 11 Pro 10.0.26300 (x64, 日本語OS), 一般ユーザー (Administrator ではない)
電源プラン: 元プラン 381b4222-f694-41f0-9685-ff5bb260df2e（AC: 画面消灯 2700秒 / スリープ 0秒）を複製して検証

> 注意: 画面消灯の入力停止時間は、検証中に端末を操作していた入力（リモートデスクトップ等）があると「アイドル0秒」のままになり消灯しない。約10秒消灯の確認は、利用者による入力が止まっている時間帯に行う必要がある。計画の有効化・スリープ抑止・復元は入力と無関係に確認できる。

## 1. 実機で確認できたこと

| 項目 | 結果 | 根拠 |
| --- | --- | --- |
| 標準ユーザー権限で `PowerDuplicateScheme` / AC値設定 / 有効化 / 削除ができる | 成功 | `scripts/verify-display-wake.ps1` を管理者なしで実行し、全APIの戻り値 rc=0 |
| 日本語OSで動作（GUIDで識別、表示名に依存しない） | 成功 | 日本語プラン名の環境で複製・切替・復元・削除を確認 |
| AC時の画面消灯 10秒 | 確認済み（入力が止まっている間） | 2分スモーク実行（13:55:37）で `EVENT displayOff` が発生し、1秒後にマウス入力を送って `displayOn` を確認 |
| マウス入力で画面復帰 | 確認済み | 上記スモークの `wake nudge sent=True` と復帰後の `displayOn` |
| 夜間プランの AC 値 = 画面消灯10秒 / スリープ0秒 | 成功 | `verify-display-wake.ps1` が設定後に `PowerReadACValueIndex` で照会し一致を確認 |
| 元の30分/45分設定を上書きしない | 成功 | 実機では元プランのAC画面消灯2700秒（45分相当の2700秒）が不変のまま復帰。単体テストで1800/2700秒の保持を確認 |
| DC値不変 | 成功 | 実機で夜間プランのDC値が元プランと同値、元プランのDC値も不変（`scripts/e2e-cli.ps1`）。単体テストでも確認 |
| 他プランを削除しない | 成功 | 検証前後のプラン一覧を比較し、Nightshift所有の夜間プランのみ削除 |
| 1時間以上の継続（アイドルスリープしない） | 成功 | 65分実行（14:02:14開始）で、元の短いスリープ設定を超えて毎分のハートビートが継続し、途中スリープ（GAP）なし |
| 60秒スリープの元設定に戻す | 成功 | 検証用の元プランをスリープ60秒に設定してから65分実行し、復帰後に元プランが再有効化された |
| 復元（元プランGUIDへ戻す / 所有プラン削除） | 成功 | 65分実行の finally で restore rc=0 / delete rc=0、残存プランなし |
| 状態ファイル破損時に電源プランを変更しない | 成功 | `scripts/e2e-cli.ps1` の破損JSONテスト（status/recover は失敗しアクティブプラン不変）。単体テストも確認 |
| 外部プラン変更時に勝手に切り替えない | 成功 | `scripts/e2e-cli.ps1` で別プランを手動有効化→disable が ExternalPlanChange で失敗し、recover は外部プランを維持したまま所有プランのみ整理 |
| CLI E2E 全体 | 成功 | `scripts/e2e-cli.ps1` が 31 チェックすべて PASS（2026-12-29 15:07–15:08、終了コード0）。元プラン・DC値不変、余剰プランなし |
| 二重起動・連打の排他 | 成功（単体テスト） | ModeServiceTests の同一インスタンス / プロセス間ミューテックス競合テスト、Trapping guard で確認 |
| `powercfg /requests` にこのアプリの要求がないこと | 成功 | 検証中 `powercfg /requests` は空。Nightshiftは電源要求を登録しない |
| ポリシーによる制約 | 確認 | 管理者権限の `powercfg /requestsoverride` は参照できず（管理者なし）。一般ユーザーでは空 |
| 夜間中の操作中は画面点灯を維持し、入力停止後に自動で再消灯 | 成功（実機確認含む） | トレイアプリの NightDisplayGuard が `GetLastInputInfo` の入力アイドル時間を確認し、操作中は点灯を維持、入力停止10秒後に `SC_MONITORPOWER` の消灯を再要求するよう修正。実機で1秒ごとにマウス入力すると15秒間点灯を維持し（state=1のみ）、入力停止から約10秒後に消灯（state=0）することを確認（2026-12-29 18:42）。単体テストも成功 |
| `Ctrl+Alt+N` で画面を一時表示 | 成功（実機確認） | 夜間モード中に `Ctrl+Alt+N` を送ると画面が点灯し、15秒の一時表示後に再び消灯制御へ戻ることを確認（2026-12-29 18:22–18:23、表示状態の通知で state=1 → 15秒後に state=0）。単体テストも成功 |
| Windows 11 でトレイアイコンが隠れず表示される | 成功（実機確認） | 起動時に `HKCU\Control Panel\NotifyIconSettings` の該当エントリへ `IsPromoted=1` を設定し、通知領域の可視ボタンに `Nightshift — 通常モード (AC接続)` が表示されることを UI Automation で確認（2026-12-30 14:00、Windows 11 Pro 10.0.26300）。単体テスト 6 件も成功 |

## 2. 未検証・非対応環境

- **Modern Standby (S0 低電力アイドル) 端末**: 検証端末は S3 スタンバイのみで S0 非対応。Modern Standby での挙動は未検証。
- **バッテリー駆動**: 夜間モードの効果は AC 接続時のみ保証。バッテリー時は元プランの値を維持し、トレイに警告を表示する。
- **ロック画面・組織ポリシー・アプリのディスプレイ要求**: 画面消灯タイムアウトを上書きすることがある。回避しない。
- **Windows on ARM / 他言語OS**: 未検証。
- **タスクトレイUIの操作E2E**: 自動化はせず、内部の ModeService/CLI 経路と単体テスト、アイコン生成のビルドで確認。UIは `TrayApplicationContext` のコードレビューとビルドで検証。

## 3. 方式の決定

- 言語/フレームワーク: C# / .NET 10 LTS / WinForms NotifyIcon。
- バックエンド: powrprof ネイティブAPI（PowerGetActiveScheme / PowerEnumerate / PowerDuplicateScheme / PowerWriteACValueIndex / PowerReadACValueIndex / PowerReadDCValueIndex / PowerSetActiveScheme / PowerDeleteScheme / PowerWriteFriendlyName）。`powercfg` のシェル実行は使用しない。
- `PowerDuplicateScheme` に新GUIDを渡すことで、複製先GUIDを事前に決められる。これにより復旧記録と実際に作成されるプランのGUIDが一致し、管理者権限が必要な `powercfg /duplicatescheme` を使わずに済む。
- 状態保存: `%LOCALAPPDATA%\Nightshift\session.json` に原子的保存（同一ディレクトリの一時ファイルに WriteThrough + Flush(true) → `File.Move` で置換）。

## 4. 再現手順

### 4.1 ビルドと単体テスト

```powershell
dotnet build Nightshift.slnx -c Release
dotnet test tests/Nightshift.Core.Tests/Nightshift.Core.Tests.csproj -c Release
```

> 本環境では `dotnet test` の testhost が `System.ComponentModel.Win32Exception (5): アクセスが拒否されました。`（TestHost の親プロセス監視の OpenProcess で失敗）により起動できないことがある。その場合はリフレクションでテストを実行する:
> `pwsh -NoProfile -File "$env:TEMP\nightshift-run-tests.ps1"`（29 passed / 0 failed, Debug DLL 対象）。

### 4.2 画面消灯・スリープ抑止の実機確認（管理者不要）

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\verify-display-wake.ps1 `
  -DurationMinutes 65 -OriginalSleepSeconds 60 `
  -LogPath "$env:TEMP\nightshift-verify-65.log" `
  -MetaPath "$env:TEMP\nightshift-verify-65-meta.json"
```

- `DurationMinutes`: 継続確認する分数。1時間以上の確認は 65 を指定。
- `OriginalSleepSeconds`: 元プランを複製した検証用プランのスリープ秒数。短い値（60秒）にして、夜間プランが実際にスリープを抑止していることを超えられるか確認する。
- スクリプトは `finally` で元プランへ戻し、所有プランを削除する。
- 約10秒消灯を見るには、実行中に実機の入力（マウス/キーボード）を止めること。

### 4.3 CLI 実機E2E（管理者不要）

```powershell
dotnet build src\Nightshift.Cli\Nightshift.Cli.csproj -c Debug
pwsh -NoProfile -File scripts\e2e-cli.ps1 -LogPath "$env:TEMP\nightshift-e2e.log"
```

詳細は [scripts/e2e-cli.md](../scripts/e2e-cli.md) を参照。

> 本検証環境では `C:\apps` 配下が低整合性ラベル（Low IL）で、その配下の実行ファイルから `%TEMP%` への書き込みが拒否された。E2E は CLI 出力を通常の場所へコピーしてから実行している（`-Cli` 引数）。一般的な Windows の通常ユーザー環境では発生しない。

### 4.4 手動復旧手順

[README.md](../README.md) の「復旧手順 (Recovery)」を参照。特定済みGUID（`session.json` の `originalPlanId` / `nightPlanId`）のみを操作する。

## 5. Microsoft Store パッケージ検証（2026-12-30）

| 項目 | 結果 | 根拠 |
| --- | --- | --- |
| MSIX / `.msixupload` の生成 | 成功 | `pwsh -NoProfile -File scripts/build-msix.ps1 -Version 0.1.0.0` で `artifacts/store/nightshift-0.1.0.0-win-x64.msix` と `.msixupload` を生成 |
| パッケージ版の起動（loose registration） | 成功 | `%TEMP%\nightshift-store-test` に payload を置き、Identity `Tonbiattack.NightshiftStoreTest` で `Add-AppxPackage -Register` 後、`explorer.exe shell:AppsFolder\Tonbiattack.NightshiftStoreTest_sbagk81ekggrc!Nightshift` で起動（pid 41640） |
| パッケージ版のトレイアイコン登録 | 成功（Medium IL の場所） | `NotifyIconSettings` に `REG 13828065481597627007 => C:\Users\teni2\AppData\Local\Temp\nightshift-store-test\Nightshift.exe` を確認 |
| パッケージ版のトレイアイコン自動表示（`IsPromoted`） | 成功（2026-12-30 15:41、0.1.1.0 時点） | `store/AppxManifest.xml` に `unvirtualizedResources` capability と `virtualization:RegistryWriteVirtualization` の `ExcludedKey`（`HKEY_CURRENT_USER\Control Panel\NotifyIconSettings`）を追加。Identity `tonbiattack.NightshiftStoreTest` で loose registration し、`HKCU\Control Panel\NotifyIconSettings\14259527116363042843` の `IsPromoted=1` と通知領域の太陽アイコン表示を確認。この capability は審査で却下されたため 0.1.2.0 で削除した（§6 を参照） |
| トレイメニューの表示 | 成功 | 右クリックメニューで「夜間モード / 通常モード / 画面を一時表示 (Ctrl+Alt+N) / 終了」を確認（通常モード時は復旧項目を非表示） |
| Store 用スクリーンショット | 作成済み | `store/screenshots/01-tray-menu.png`（トレイメニュー）と `02-tray-icon.png`（通知領域常駐）を 1920x1080 で作成 |
| Partner Center への提出・公開 | 公開済み（2027-01-02） | Muse が提出・公開。Store ページ https://apps.microsoft.com/detail/9P51M2L3ZBR0 、v0.1.2.0、Partner Center の状態は「Microsoft Store で取り扱い中」。手順は [docs/store-submission.md](store-submission.md) |

> 注意: `C:\apps` 配下は Low Integrity Level のため、そこに置いた実行ファイルでは通知領域のトレイアイコンが登録されない。同じ payload を `%TEMP%` や `C:\Users\<user>\apps` など Medium IL の場所に置くと登録される。Store からインストールされる MSIX は `WindowsApps` 配下なのでこの問題は発生しない見込み。ローカル検証は Medium IL の場所で行うこと。

> Store 版にはトレイアプリのみを同梱する。CLI は GitHub Releases の zip で配布する。

## 6. 認定指摘への対応（2026-12-31、0.1.2.0）

Partner Center の認定結果（2026-12-30）で次の2点が指摘された。

1. Search Terms（10.1.3）: Global 掲載情報のキーワードに他製品名「Windows」が含まれていた。掲載文から削除し、`store/listing/*.md` のキーワードも「ディスプレイ / display」に置き換えた。
2. Capabilities（10.6.3）: `unvirtualizedResources` が却下された。Store 版ではこの capability を使用しない方針（選択肢 A）とし、`store/AppxManifest.xml` から `unvirtualizedResources` と `virtualization:RegistryWriteVirtualization`（`HKEY_CURRENT_USER\Control Panel\NotifyIconSettings` の ExcludedKey）を削除した。Store 版のトレイアイコンは Windows 11 の既定どおりオーバーフロー領域に表示され、表示領域へ常時表示するにはユーザーが手動でドラッグする。

| 項目 | 結果 | 根拠 |
| --- | --- | --- |
| バージョン更新 | 成功 | `store/AppxManifest.xml` の Version を `0.1.2.0`、`src/Nightshift.App/Nightshift.App.csproj` の Version を `0.1.2` に変更。CI・README・`docs/store-submission.md` の参照も 0.1.2.0 に更新 |
| MSIX / `.msixupload` の生成 | 成功 | `pwsh -NoProfile -File scripts/build-msix.ps1 -Version 0.1.2.0` で `artifacts/store/nightshift-0.1.2.0-win-x64.msix` と `.msixupload` を生成 |
| パッケージ内マニフェストの検証 | 成功 | 展開した `AppxManifest.xml` で Name=`tonbiattack.Nightshiftbytonbiattack`、Publisher=`CN=2F14A66E-02DF-43E2-93E0-5C5900B38D2E`、Version=`0.1.2.0`、DisplayName=`Nightshift by tonbiattack`、Capabilities=`runFullTrust` のみ、`unvirtualizedResources` と `RegistryWriteVirtualization` が 0 件であることを確認 |
| ビルド | 成功 | `dotnet build Nightshift.slnx -c Release` が警告 0・エラー 0 |
| 単体テスト | 未実行（ローカル環境制約） | `dotnet test` は Testhost 起動時に `System.ComponentModel.Win32Exception (5): アクセスが拒否されました` で中止された（TestPlatform の `Process.EnsureWatchingForExit` が親プロセスを開けない）。CI の Unit tests で検証する |
