# Nightshift

Keep your Windows PC awake overnight for long-running AI agents, while letting the display turn off after 10 seconds. Restore your original power plan when you're back.

Windows PCで長時間動作するAIエージェントを稼働させたまま、ディスプレイだけを短時間で消灯し、朝は元の電源設定に戻すツールです。

> Status: Planning / not yet implemented.

## Planned features

- One-click toggle from the Windows notification area.
- Night mode: display idle timeout of 10 seconds; automatic idle sleep disabled while plugged in.
- Normal mode: restore the original power plan, without rewriting its timeout settings.
- Safe recovery after app crashes or interrupted operations.
- Local-only operation, no agent integration or cloud account required.

Nightshift does not bypass organizational power policies, prevent manual shutdown, or guarantee uninterrupted agent execution.

## Documentation

- [Requirements and technical specification (Japanese)](docs/spec.md)
- [Development issues](https://github.com/tonbiattack/nightshift/issues)
