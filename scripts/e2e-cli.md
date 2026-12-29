# Nightshift CLI 実機E2Eテスト

通常の操作（enable/status/disable/recover）、外部プラン変更、破損した状態ファイルの扱い、
プラン一覧とDC値の不変性を、実機の電源プランを使って確認するスクリプトです。
管理者権限は不要です。開始前に有効なプランを保存し、`finally` で元のプランへ戻して
Nightshift が作成したテスト用プランだけを削除します。

```powershell
pwsh -NoProfile -File scripts/e2e-cli.ps1 -LogPath "$env:TEMP\nightshift-e2e.log"
```

テスト内容:

1. 有効なプランのGUID・AC/DC値・プラン一覧を記録
2. `nightshift-cli enable` → 夜間プランが有効・AC値が 10秒/0・DC値が元プランと同一
3. 新しいプロセスで `status` → Night と表示
4. `nightshift-cli recover`（クラッシュ後の復旧相当）→ 元プランへ復帰、夜間プラン削除
5. `nightshift-cli enable` → 別の既存プランを手動で有効化（外部変更）→ `disable` が
   `ExternalPlanChange` で失敗し、勝手に切り替えないことを確認
6. `recover` → 外部プランはそのまま、Nightshift 所有の夜間プランだけ削除
7. 破損した状態ファイル（`NIGHTSHIFT_STATE_FILE` で隔離）→ `status` が失敗し、
   電源プランを変更しない
8. 元のプランを再有効化し、プラン一覧・DC値・元のAC値が不変であることを確認

注意:

- 実機で電源プランを一時的に切り替えます。他の電源設定ツールと同時に実行しないでください。
- 元のプランは変更せず、複製した夜間プランだけを変更します。
- 画面消灯（約10秒）と1時間以上の継続は `scripts/verify-display-wake.ps1` で確認します。
