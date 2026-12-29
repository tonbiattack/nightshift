# Nightshift Privacy Policy

Effective date: 2026-12-30

Nightshift is a local Windows utility that adjusts power-plan settings and display power behavior. It does not collect, transmit, sell, or share personal data.

## What Nightshift accesses

Nightshift uses Windows APIs to:

- Read and change power-plan settings on the local device.
- Read the last input time to decide when the display should turn off.
- Register for display power notifications.
- Register a global hotkey (`Ctrl+Alt+N`).
- Read and write a local recovery record at `%LOCALAPPDATA%\Nightshift\session.json`.

## Network and telemetry

Nightshift does not make network requests. It has no accounts, analytics, telemetry, advertising, or third-party services. No data leaves the device.

## Data retention

The only persistent data Nightshift writes is the local recovery record described above. It is used to restore the original power plan after an interrupted operation. You can delete it after restoring the original plan.

## Microsoft Store

The Microsoft Store version includes the tray application only. The CLI is distributed separately through GitHub Releases. The Store package uses the same local-only behavior described in this policy.

## Contact

Questions about this policy can be sent through the project's issue tracker:

https://github.com/tonbiattack/nightshift/issues

---

# Nightshift プライバシーポリシー

制定日: 2026-12-30

Nightshift は、Windows の電源プラン設定とディスプレイの消灯動作を調整するローカルユーティリティです。個人データの収集、送信、販売、共有は行いません。

## アクセスする情報

Nightshift は Windows API を使用して、次の処理を行います。

- ローカル端末の電源プラン設定の読み取りと変更
- 最後の入力時刻の取得（ディスプレイ消灯の判定用）
- ディスプレイの電源状態通知の登録
- グローバルホットキー（`Ctrl+Alt+N`）の登録
- ローカルの復旧記録 `%LOCALAPPDATA%\Nightshift\session.json` の読み書き

## ネットワークとテレメトリー

Nightshift はネットワーク通信を行いません。アカウント、分析、テレメトリー、広告、第三者サービスはありません。データが端末外へ送信されることはありません。

## データの保持

Nightshift が保存するデータは、上記のローカル復旧記録のみです。操作が中断された場合に元の電源プランを復元するために使用します。元のプランを復元した後は削除できます。

## Microsoft Store

Microsoft Store 版にはトレイアプリのみが含まれます。CLI は GitHub Releases で別途配布しています。Store 版も、このポリシーに記載したローカル完結の動作と同じです。

## お問い合わせ

このポリシーに関する質問は、プロジェクトの Issue トラッカーへお願いします。

https://github.com/tonbiattack/nightshift/issues
