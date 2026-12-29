using System.Text.Json;
using System.Text.Json.Serialization;
using Nightshift.Core.Power;
using Nightshift.Core.Service;
using Nightshift.Core.State;

namespace Nightshift.Cli;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintUsage();
            return args.Length == 0 ? 2 : 0;
        }

        var command = args[0].ToLowerInvariant();
        var json = args.Skip(1).Any(a => a is "--json");
        if (!json && args.Skip(1).Any(a => a is not "--json"))
        {
            Console.Error.WriteLine("不明な引数です。--json のみ指定できます。");
            PrintUsage();
            return 2;
        }

        var service = new ModeService(
            new NativePowerController(),
            new SessionStore(SessionStore.DefaultStateFilePath),
            new NativePowerSourceMonitor());

        try
        {
            return command switch
            {
                "status" => RunInspect(service, json),
                "enable" => RunOperation(service.EnableNight(), json),
                "disable" => RunOperation(service.DisableNight(), json),
                "recover" => RunOperation(service.Recover(), json),
                _ => UnknownCommand(command)
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"予期しないエラー: {ex.Message}");
            return 1;
        }
    }

    private static int RunInspect(ModeService service, bool json)
    {
        var status = service.Inspect();
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(status, JsonOptions));
        }
        else
        {
            WriteStatus(status);
        }

        return status.State == NightshiftModeState.Normal || status.State == NightshiftModeState.Night ? 0 : 1;
    }

    private static int RunOperation(OperationResult result, bool json)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
        }
        else
        {
            Console.WriteLine(result.Message);
            if (!result.Success)
            {
                Console.Error.WriteLine(result.Status.Message);
            }
        }

        return result.Success ? 0 : 1;
    }

    private static void WriteStatus(NightshiftStatus status)
    {
        Console.WriteLine($"状態: {StateLabel(status.State)}");
        Console.WriteLine($"有効な電源プラン: {status.ActivePlanName ?? "(不明)"} {FormatGuid(status.ActivePlanId)}");
        Console.WriteLine($"元の電源プラン: {status.OriginalPlanName ?? "(なし)"} {FormatGuid(status.OriginalPlanId)}");
        Console.WriteLine($"夜間プラン: {status.NightPlanName ?? "(なし)"} {FormatGuid(status.NightPlanId)}");
        Console.WriteLine($"電源: {PowerLabel(status.IsOnAcPower)}");
        Console.WriteLine($"メッセージ: {status.Message}");
    }

    private static string StateLabel(NightshiftModeState state) => state switch
    {
        NightshiftModeState.Normal => "通常",
        NightshiftModeState.Night => "夜間",
        NightshiftModeState.Switching => "切替中",
        NightshiftModeState.RecoveryRequired => "復旧必要",
        _ => state.ToString()
    };

    private static string FormatGuid(Guid? id) => id is null ? "" : $"({id.Value:D})";

    private static string PowerLabel(bool? onAc) => onAc switch
    {
        true => "AC接続",
        false => "バッテリー",
        null => "不明"
    };

    private static int UnknownCommand(string command)
    {
        Console.Error.WriteLine($"不明なコマンドです: {command}");
        PrintUsage();
        return 2;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("""
            使い方: nightshift-cli <status|enable|disable|recover> [--json]

            status    現在のモードと電源プランを表示（確認できた場合のみ終了コード0）
            enable    夜間モードへ切り替え
            disable   通常モードへ復帰し、Nightshiftが作成した夜間プランを削除
            recover   途中状態・外部変更・クラッシュ後の復旧を実行

            終了コード: 0=成功/通常・夜間、1=操作失敗または復旧必要、2=引数エラー
            状態ファイルは %LOCALAPPDATA%\Nightshift\session.json に保存（NIGHTSHIFT_STATE_FILE で上書き可）。
            """);
    }
}
