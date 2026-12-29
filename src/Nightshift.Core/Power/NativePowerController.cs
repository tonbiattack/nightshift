using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace Nightshift.Core.Power;

/// <summary>
/// Windows power-plan backend implemented with powrprof native APIs. GUIDs are identifiers;
/// localized display names are read for display only and never used to identify a plan.
/// </summary>
public sealed class NativePowerController : IPowerController
{
    private const uint ErrorSuccess = 0;
    private const uint ErrorMoreData = 234;
    private const uint ErrorNoMoreItems = 259;
    private const uint AccessScheme = 16;
    private const int GuidSize = 16;

    private const int ErrorAccessDenied = 5;
    private const int ErrorFileNotFound = 2;
    private const int ErrorInvalidParameter = 87;
    private const int ErrorNotFound = 1168;

    public Guid GetActivePlanId()
    {
        var result = PowerGetActiveScheme(IntPtr.Zero, out var buffer);
        ThrowIfError(result, "PowerGetActiveScheme");
        try
        {
            return Marshal.PtrToStructure<Guid>(buffer);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public IReadOnlyList<PowerPlanInfo> ListPlans()
    {
        var plans = new List<PowerPlanInfo>();
        var buffer = Marshal.AllocHGlobal(GuidSize);
        try
        {
            for (uint index = 0; ; index++)
            {
                uint size = GuidSize;
                var result = PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, AccessScheme, index, buffer, ref size);
                if (result == ErrorNoMoreItems)
                {
                    break;
                }

                ThrowIfError(result, "PowerEnumerate");
                if (size != GuidSize)
                {
                    throw new PowerOperationException(PowerFailureKind.Unsupported, "電源プラン一覧の応答サイズが想定と異なります。");
                }

                var id = Marshal.PtrToStructure<Guid>(buffer);
                plans.Add(new PowerPlanInfo(id, ReadName(id)));
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }

        return plans;
    }

    public uint ReadAcValue(Guid planId, PowerSetting setting)
    {
        var subGroup = setting.SubGroup;
        var settingId = setting.Setting;
        var result = PowerReadACValueIndex(IntPtr.Zero, ref planId, ref subGroup, ref settingId, out var value);
        ThrowIfError(result, "PowerReadACValueIndex");
        return value;
    }

    public uint ReadDcValue(Guid planId, PowerSetting setting)
    {
        var subGroup = setting.SubGroup;
        var settingId = setting.Setting;
        var result = PowerReadDCValueIndex(IntPtr.Zero, ref planId, ref subGroup, ref settingId, out var value);
        ThrowIfError(result, "PowerReadDCValueIndex");
        return value;
    }

    public void Duplicate(Guid sourcePlanId, Guid newPlanId, string friendlyName)
    {
        // PowerDuplicateScheme takes a GUID** for the destination. Passing a pointer to our planned
        // GUID makes Windows create the scheme with exactly that GUID, so the recovery record and
        // the created plan cannot diverge, and no elevation-requiring powercfg /duplicatescheme is needed.
        var destination = Marshal.AllocHGlobal(GuidSize);
        try
        {
            Marshal.StructureToPtr(newPlanId, destination, false);
            var result = PowerDuplicateScheme(IntPtr.Zero, ref sourcePlanId, ref destination);
            ThrowIfError(result, "PowerDuplicateScheme");
        }
        finally
        {
            Marshal.FreeHGlobal(destination);
        }

        if (!ListPlans().Any(p => p.Id == newPlanId))
        {
            throw new PowerOperationException(PowerFailureKind.PlanNotFound, "複製した夜間プランを一覧から確認できませんでした。");
        }

        Rename(newPlanId, friendlyName);
    }

    public void Rename(Guid planId, string friendlyName)
    {
        var bytes = Encoding.Unicode.GetBytes(friendlyName + "\0");
        var result = PowerWriteFriendlyName(IntPtr.Zero, ref planId, IntPtr.Zero, IntPtr.Zero, bytes, (uint)bytes.Length);
        ThrowIfError(result, "PowerWriteFriendlyName");
    }

    public void SetAcValue(Guid planId, PowerSetting setting, uint value)
    {
        var subGroup = setting.SubGroup;
        var settingId = setting.Setting;
        var result = PowerWriteACValueIndex(IntPtr.Zero, ref planId, ref subGroup, ref settingId, value);
        ThrowIfError(result, "PowerWriteACValueIndex");
    }

    public void SetActive(Guid planId)
    {
        var result = PowerSetActiveScheme(IntPtr.Zero, ref planId);
        ThrowIfError(result, "PowerSetActiveScheme");
    }

    public void Delete(Guid planId)
    {
        var result = PowerDeleteScheme(IntPtr.Zero, ref planId);
        ThrowIfError(result, "PowerDeleteScheme");
    }

    private string ReadName(Guid planId)
    {
        uint required = 0;
        var result = PowerReadFriendlyName(IntPtr.Zero, ref planId, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ref required);
        if (result != ErrorSuccess && result != ErrorMoreData)
        {
            ThrowIfError(result, "PowerReadFriendlyName");
        }

        if (required == 0)
        {
            return planId.ToString("D");
        }

        var buffer = Marshal.AllocHGlobal((int)required);
        try
        {
            uint size = required;
            result = PowerReadFriendlyName(IntPtr.Zero, ref planId, IntPtr.Zero, IntPtr.Zero, buffer, ref size);
            ThrowIfError(result, "PowerReadFriendlyName");
            var name = Marshal.PtrToStringUni(buffer);
            return string.IsNullOrWhiteSpace(name) ? planId.ToString("D") : name;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static void ThrowIfError(uint result, string operation)
    {
        if (result == ErrorSuccess)
        {
            return;
        }

        var kind = (int)result switch
        {
            ErrorAccessDenied => PowerFailureKind.AccessDenied,
            ErrorFileNotFound or ErrorInvalidParameter or ErrorNotFound => PowerFailureKind.PlanNotFound,
            _ => PowerFailureKind.Unknown
        };

        var detail = new Win32Exception((int)result).Message;
        throw new PowerOperationException(kind, $"{operation} が失敗しました ({result}): {detail}", (int)result);
    }

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid schemeGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerDeleteScheme(IntPtr rootPowerKey, ref Guid schemeGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerDuplicateScheme(IntPtr rootPowerKey, ref Guid sourceSchemeGuid, ref IntPtr destinationSchemeGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerEnumerate(
        IntPtr rootPowerKey,
        IntPtr schemeGuid,
        IntPtr subGroupOfPowerSettingsGuid,
        uint accessFlags,
        uint index,
        IntPtr buffer,
        ref uint bufferSize);

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadFriendlyName(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        IntPtr subGroupOfPowerSettingsGuid,
        IntPtr powerSettingGuid,
        IntPtr buffer,
        ref uint bufferSize);

    [DllImport("powrprof.dll")]
    private static extern uint PowerWriteFriendlyName(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        IntPtr subGroupOfPowerSettingsGuid,
        IntPtr powerSettingGuid,
        byte[] buffer,
        uint bufferSize);

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadACValueIndex(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid,
        out uint acValueIndex);

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadDCValueIndex(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid,
        out uint dcValueIndex);

    [DllImport("powrprof.dll")]
    private static extern uint PowerWriteACValueIndex(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid,
        uint acValueIndex);
}

