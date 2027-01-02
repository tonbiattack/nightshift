<p align="center">
  <img src="assets/icon.png" width="96" height="96" alt="Nightshift icon">
</p>

<h1 align="center">Nightshift</h1>

<p align="center">Keep your Windows PC awake overnight for long-running AI agents, while letting the display turn off after 10 seconds.</p>

<p align="center">
  <a href="https://github.com/tonbiattack/nightshift/actions/workflows/ci.yml"><img src="https://github.com/tonbiattack/nightshift/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/tonbiattack/nightshift" alt="License"></a>
  <a href="https://github.com/tonbiattack/nightshift/releases"><img src="https://img.shields.io/github/v/release/tonbiattack/nightshift?display_name=tag" alt="Release"></a>
  <img src="https://img.shields.io/badge/platform-Windows%2011%20x64-0078D4" alt="Platform">
</p>

Windows PC で長時間動く AI エージェントやバッチ処理を稼働させたまま、ディスプレイだけを 10 秒で消灯し、朝に元の電源設定へ戻すためのツールです。通知領域のトレイアプリと、UI なしで操作できる CLI を同梱しています。

> [!NOTE]
> 現在は MVP です。実機で確認できた範囲は [docs/verification.md](docs/verification.md) にまとめています。

## 特徴

- **夜間モード**: AC 電源接続時、ディスプレイのアイドル消灯を 10 秒に設定し、アイドルスリープを無効化します。元の電源プランは書き換えず、複製した専用プランだけを変更します。
- **操作中は点灯、止めれば再消灯**: 夜間モード中は入力がある間ディスプレイを点けたままにし、入力が 10 秒止まると再び消灯します。通知やアプリで画面が復帰しても同じルールで消灯します。
- **一時表示**: `Ctrl+Alt+N` またはトレイメニューで 15 秒だけ画面を点灯できます。
- **通常モード**: 元のプランを GUID で復元し、Nightshift が作成した夜間プランだけを削除します。
- **クラッシュ復旧**: 操作途中の状態を `%LOCALAPPDATA%\Nightshift\session.json` に記録し、起動時・トレイメニュー・CLI から復旧できます。
- **ローカル完結**: ネットワーク通信なし、アカウント不要、エージェント連携なし。
- **表示言語**: トレイのラベルは日本語/英語（OS の UI 言語に追従）。CLI の出力は日本語です。

## 動作の仕組み

Nightshift は Windows の電源プランを複製し、複製したプランの AC 設定だけを変更します。

- ディスプレイのアイドル消灯: 10 秒
- アイドルスリープ: 無効
- 元のプランと DC（バッテリー）設定: 変更しない

夜間モード中は `GetLastInputInfo` で入力の有無を監視し、入力が止まって 10 秒経過したら `SC_MONITORPOWER` でディスプレイを消灯します。画面が通知などで復帰した場合も、入力がなければ再び消灯します。`Ctrl+Alt+N` で一時的に点灯した場合は 15 秒後に夜間モードの制御へ戻ります。

Nightshift は組織の電源ポリシーを回避したり、手動のシャットダウンやスリープを禁止したりしません。

## 必要環境

- Windows 11 x64
- ビルドする場合のみ .NET SDK 10
- 実行ファイルは self-contained なので、.NET のインストールは不要
- 管理者権限は不要（`asInvoker`）

## ダウンロード

Microsoft Store から入手できます（自動更新）。

[![Microsoft Store](https://img.shields.io/badge/Microsoft%20Store-Nightshift%20by%20tonbiattack-0067b8?logo=microsoft)](https://apps.microsoft.com/detail/9P51M2L3ZBR0)

GitHub Releases からは `nightshift-win-x64.zip` も取得できます。zip には次の 2 つの実行ファイルが入っています。

- `Nightshift.exe`: 通知領域のトレイアプリ
- `Nightshift.Cli.exe`: UI なしの CLI

CI でも main ブランチのビルドを artifact として公開しています。

## Microsoft Store

[Microsoft Store](https://apps.microsoft.com/detail/9P51M2L3ZBR0) で公開中です（Store ID `9P51M2L3ZBR0`、バージョン 0.1.2.0）。

Store 版は通知領域のトレイアプリのみを同梱します。CLI は GitHub Releases の zip を利用してください。提出用の MSIX パッケージ、Store アセット、掲載文、プライバシーポリシー、提出手順は [`store/`](store/) と [docs/store-submission.md](docs/store-submission.md) にあります。

## 使い方

### トレイアプリ

1. zip を展開し、`Nightshift.exe` を実行します（例: `%LOCALAPPDATA%\Programs\Nightshift`）。
2. 通知領域のアイコンを左クリックすると、夜間モードと通常モードを切り替えます。
3. 右クリックメニュー: 夜間モード / 通常モード / 画面を一時表示 (Ctrl+Alt+N) / 復旧 / 終了。
4. 終了時は通常モードへの復帰を試みます。失敗した場合は復旧記録を残して確認します。

インストーラーはありません。スタートメニューのショートカットは必要に応じて手動で作成してください。自動起動は既定で登録されません。

Windows 11 では新しいトレイアイコンが既定で非表示領域（オーバーフロー）に置かれます。GitHub Releases 版の Nightshift は起動時に `HKCU\Control Panel\NotifyIconSettings` の自身のエントリへ `IsPromoted=1` を設定し、通知領域に直接表示されるようにします。Microsoft Store 版は `unvirtualizedResources` を使用しないため、この書き込みは Explorer に反映されず、オーバーフロー領域に表示されます（必要に応じて表示領域へドラッグしてください）。

### CLI

```powershell
Nightshift.Cli.exe status
Nightshift.Cli.exe enable
Nightshift.Cli.exe disable
Nightshift.Cli.exe recover
Nightshift.Cli.exe status --json
```

終了コード: `0` 成功/通常・夜間、`1` 操作失敗または復旧必要、`2` 引数エラー。テスト用に環境変数 `NIGHTSHIFT_STATE_FILE` で状態ファイルを差し替えられます。

## 復旧手順

Nightshift は `%LOCALAPPDATA%\Nightshift\session.json` に、元のプラン GUID、Nightshift が作成した夜間プラン GUID、処理フェーズを記録します。起動時に未完了の操作があれば復旧を案内します。トレイメニューの「復旧」または CLI からも実行できます。

```powershell
Nightshift.Cli.exe status
Nightshift.Cli.exe recover
```

### アプリが起動できない場合の手動復旧

1. プラン一覧と現在のプランを確認します。

   ```powershell
   powercfg /list
   powercfg /getactivescheme
   ```

2. 現在のプランが夜間プラン（`Nightshift Night`、`session.json` の `nightPlanId`）なら、`originalPlanId` に記録された元のプランだけを有効化します。

   ```powershell
   powercfg /setactive <originalPlanId>
   powercfg /getactivescheme
   ```

3. 元のプランが有効になったことを確認してから、`nightPlanId` の夜間プランだけを削除します。

   ```powershell
   powercfg /delete <nightPlanId>
   ```

4. 元のプランが有効であることを確認したら、復旧記録を削除します。

   ```powershell
   Remove-Item "$env:LOCALAPPDATA\Nightshift\session.json"
   ```

CLI とトレイアプリは、自分が作成したプラン以外を削除・切り替えしません。不明なプランは削除しないでください。

## アンインストール

### GitHub Releases 版

1. トレイメニューの「終了」で通常モードへ戻して終了します。
2. 展開したフォルダと `%LOCALAPPDATA%\Nightshift\` を削除します。

### Microsoft Store 版

1. トレイメニューの「終了」で通常モードへ戻して終了します。
2. Windows の「設定」>「アプリ」>「インストールされているアプリ」から Nightshift をアンインストールします。

```powershell
Get-AppxPackage tonbiattack.Nightshiftbytonbiattack | Remove-AppxPackage
```

レジストリへの登録はありません。

## 制限事項・未検証環境

- 実機検証: Windows 11 Pro 10.0.26300（日本語ロケール）、標準ユーザー、AC 電源、S3 スタンバイ。詳細は [docs/verification.md](docs/verification.md)。
- 未検証: Modern Standby (S0 low power idle)、バッテリー駆動時の挙動、ロック画面・組織ポリシー・アプリのディスプレイ要求、Windows on ARM、他言語 OS。
- 組織の電源ポリシー、ロック画面のタイマー、ディスプレイ要求を出すアプリ、手動スリープ、Windows Update の再起動などで実際の挙動は変わり得ます。Nightshift はこれらを回避しません。`powercfg /a` と `powercfg /requests` で確認できます。
- エージェントの起動・停止・監視は行いません。

## 開発

```powershell
dotnet build Nightshift.slnx
dotnet test tests/Nightshift.Core.Tests/Nightshift.Core.Tests.csproj
dotnet publish src/Nightshift.App/Nightshift.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/win-x64
dotnet publish src/Nightshift.Cli/Nightshift.Cli.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/win-x64
```

CI（`.github/workflows/ci.yml`）は Windows 上でビルド・テスト・publish を行い、`nightshift-win-x64.zip` と Store 用の `nightshift-0.1.2.0-win-x64.msixupload` を artifact として保存します。`v*` タグを push すると `.github/workflows/release.yml` が GitHub Release を作成し、zip と `.msixupload` を添付します。

## ドキュメント

- [仕様書](docs/spec.md)
- [実機検証結果](docs/verification.md)
- [Microsoft Store 提出手順](docs/store-submission.md)
- [プライバシーポリシー](PRIVACY.md)
- [Store 掲載文](store/listing/)
- [CLI E2E スクリプト](scripts/e2e-cli.md)
- [Issues](https://github.com/tonbiattack/nightshift/issues)

## コントリビュート

バグ報告・機能提案は [Issues](https://github.com/tonbiattack/nightshift/issues)、変更は Pull Request でお願いします。送る前に `dotnet build` と `dotnet test` が通ることを確認してください。

## ライセンス

MIT. See [LICENSE](LICENSE).
