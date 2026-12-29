namespace Nightshift.App;

/// <summary>Centralized tray strings with English fallback so labels can be translated later without touching logic.</summary>
internal static class Strings
{
    private static bool Ja => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ja", StringComparison.OrdinalIgnoreCase);

    public static string AppName => "Nightshift";
    public static string MenuNight => Ja ? "夜間モード" : "Night mode";
    public static string MenuNormal => Ja ? "通常モード" : "Normal mode";
    public static string MenuWake => Ja ? "画面を一時表示 (Ctrl+Alt+N)" : "Wake display (Ctrl+Alt+N)";
    public static string MenuExit => Ja ? "終了" : "Exit";
    public static string MenuRecover => Ja ? "復旧" : "Recover";

    public static string StateNormal => Ja ? "通常モード" : "Normal mode";
    public static string StateNight => Ja ? "夜間モード" : "Night mode";
    public static string StateSwitching => Ja ? "切替中" : "Switching";
    public static string StateRecoveryRequired => Ja ? "復旧必要" : "Recovery required";

    public static string PowerAc => Ja ? "AC接続" : "on AC";
    public static string PowerBattery => Ja ? "バッテリー" : "on battery";

    public static string AlreadyRunning => Ja
        ? "Nightshift はすでに実行中です。通知領域のアイコンから操作してください。"
        : "Nightshift is already running. Use the notification area icon.";

    public static string Starting => Ja
        ? "起動時に前回の状態を確認しています…"
        : "Checking the previous state at startup…";

    public static string RecoveryPrompt => Ja
        ? "前回の電源プラン操作が完了していません。今すぐ復旧しますか？\n\n「いいえ」を選んだ場合も、通知領域のメニューまたは nightshift-cli recover から復旧できます。"
        : "A previous power-plan operation did not finish. Recover it now?\n\nIf you choose No, you can still recover from the tray menu or nightshift-cli recover.";

    public static string ExitRestoreFailedTitle => Ja
        ? "Nightshift — 通常復帰に失敗しました"
        : "Nightshift — restore failed";

    public static string ExitRestoreFailedBody(string detail, string statePath) => Ja
        ? $"{detail}\n\n記録は {statePath} に残しています。次回起動時に再度復旧を案内します。\n手動復旧の手順は README の「復旧手順」を参照してください。\nこのまま終了しますか？"
        : $"{detail}\n\nThe recovery record is kept at {statePath}. You will be offered recovery on next launch.\nSee the recovery section in README for manual recovery.\nExit anyway?";

    public static string NightRestoreNote => Ja
        ? "終了前に通常モードへ戻そうとしています…"
        : "Restoring normal mode before exit…";

    public static string BalloonTitle => AppName;

    public static string AcWarning => Ja
        ? "バッテリー駆動中です。夜間モードの消灯・スリープ抑止はAC電源接続時を前提としています。"
        : "Running on battery. Night mode display and sleep behavior is only guaranteed on AC power.";

    public static string SwitchingBusy => Ja
        ? "電源設定を切り替えています。完了までお待ちください。"
        : "Power settings are being changed. Please wait.";

    public static string DisplayWoken(int seconds) => Ja
        ? $"画面を一時的に点けました。{seconds}秒後に再び夜間モードの消灯制御に戻ります。"
        : $"Display temporarily woken. Night display control resumes after {seconds} seconds.";

    public static string RecoveryRequiredHint(string message) => Ja
        ? $"{message}\n\n通知領域のアイコンを左クリックするか、右クリックメニューの「復旧」から復旧できます。"
        : $"{message}\n\nLeft-click the tray icon or choose Recover from the right-click menu to recover.";
}
