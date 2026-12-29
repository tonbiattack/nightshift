param(
    [string]$Cli = (Join-Path $PSScriptRoot "..\src\Nightshift.Cli\bin\Debug\net10.0\Nightshift.Cli.exe"),
    [string]$LogPath = "$env:TEMP\nightshift-e2e.log"
)

# Real-machine E2E for the CLI (no admin required). Restores the original active plan and
# deletes only the throwaway plan created by Nightshift during the test.
$ErrorActionPreference = 'Stop'
$script:failures = [System.Collections.Generic.List[string]]::new()
$script:passes = 0

function Log([string]$m) {
    $line = "{0:yyyy-MM-dd HH:mm:ss.fff} {1}" -f (Get-Date), $m
    Add-Content -Path $LogPath -Value $line -Encoding UTF8
}

function Assert([bool]$cond, [string]$name) {
    if ($cond) {
        $script:passes++
        Log "PASS $name"
    } else {
        $script:failures.Add($name)
        Log "FAIL $name"
    }
}

function Invoke-Cli([string[]]$cliArgs, [int]$expectedExit, [string]$name, [hashtable]$envVars = @{}) {
    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = $Cli
    foreach ($a in $cliArgs) { $psi.ArgumentList.Add($a) }
    $psi.ArgumentList.Add('--json')
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    foreach ($k in $envVars.Keys) { $psi.Environment[$k] = $envVars[$k] }
    $p = [System.Diagnostics.Process]::Start($psi)
    $out = $p.StandardOutput.ReadToEnd()
    $err = $p.StandardError.ReadToEnd()
    $p.WaitForExit()
    Log "$name exit=$($p.ExitCode) stdout=$($out.Trim()) stderr=$($err.Trim())"
    if ($p.ExitCode -ne $expectedExit) {
        $script:failures.Add("$name exit code expected $expectedExit got $($p.ExitCode)")
        Log "FAIL $name exit code expected $expectedExit got $($p.ExitCode)"
    }
    if (!$out.Trim().StartsWith('{')) { return $null }
    return $out | ConvertFrom-Json
}

Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class E2ENative {
    [StructLayout(LayoutKind.Sequential)] public struct GUID {
        public uint Data1; public ushort Data2; public ushort Data3;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public byte[] Data4;
    }
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr activeGuid);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid schemeGuid);
    [DllImport("powrprof.dll")] static extern uint PowerDeleteScheme(IntPtr root, ref Guid schemeGuid);
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, ref Guid schemeGuid, ref Guid sub, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid schemeGuid, ref Guid sub, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerEnumerate(IntPtr root, IntPtr scheme, IntPtr sub, uint accessFlags, uint index, IntPtr buffer, ref uint size);
    static Guid SubVideo = new Guid("7516b95f-f776-4464-8c53-06167f40cc99");
    static Guid SetVideo = new Guid("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");
    static Guid SubSleep = new Guid("238c9fa8-0aad-41ed-83f4-97be242c8f20");
    static Guid SetSleep = new Guid("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");
    public static string Active() {
        IntPtr p; if (PowerGetActiveScheme(IntPtr.Zero, out p) != 0) return null;
        try { return Marshal.PtrToStructure<Guid>(p).ToString("D"); } finally { Marshal.FreeHGlobal(p); }
    }
    public static uint Ac(string scheme, bool video) {
        var g = Guid.Parse(scheme); var s = video ? SubVideo : SubSleep; var t = video ? SetVideo : SetSleep; uint v;
        return PowerReadACValueIndex(IntPtr.Zero, ref g, ref s, ref t, out v) == 0 ? v : 0xFFFFFFFF;
    }
    public static uint Dc(string scheme, bool video) {
        var g = Guid.Parse(scheme); var s = video ? SubVideo : SubSleep; var t = video ? SetVideo : SetSleep; uint v;
        return PowerReadDCValueIndex(IntPtr.Zero, ref g, ref s, ref t, out v) == 0 ? v : 0xFFFFFFFF;
    }
    public static uint SetActive(string scheme) { var g = Guid.Parse(scheme); return PowerSetActiveScheme(IntPtr.Zero, ref g); }
    public static uint Delete(string scheme) { var g = Guid.Parse(scheme); return PowerDeleteScheme(IntPtr.Zero, ref g); }
    public static string[] List() {
        var list = new System.Collections.Generic.List<string>();
        var buf = Marshal.AllocHGlobal(16);
        try {
            for (uint i = 0; ; i++) {
                uint size = 16;
                uint rc = PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 16, i, buf, ref size);
                if (rc == 259) break;
                if (rc != 0) break;
                list.Add(Marshal.PtrToStructure<Guid>(buf).ToString("D"));
            }
        } finally { Marshal.FreeHGlobal(buf); }
        return list.ToArray();
    }
}
"@

Set-Content -Path $LogPath -Value "" -Encoding UTF8
if (!(Test-Path $Cli)) { throw "CLI not found: $Cli (run dotnet build first)" }

$original = [E2ENative]::Active()
$origAcVideo = [E2ENative]::Ac($original, $true)
$origAcSleep = [E2ENative]::Ac($original, $false)
$origDcVideo = [E2ENative]::Dc($original, $true)
$origDcSleep = [E2ENative]::Dc($original, $false)
$plansBefore = [E2ENative]::List()
$statePath = Join-Path $env:TEMP ("nightshift-e2e-state-" + [guid]::NewGuid().ToString('N') + ".json")
$external = $plansBefore | Where-Object { $_ -ne $original } | Select-Object -First 1
Log "start original=$original acVideo=$origAcVideo acSleep=$origAcSleep dcVideo=$origDcVideo dcSleep=$origDcSleep plans=$($plansBefore -join ',') external=$external"

$night = $null
$stateSaved = $false
try {
    $envMap = @{ NIGHTSHIFT_STATE_FILE = $statePath }

    $enable = Invoke-Cli @('enable') 0 'enable' $envMap
    Assert ($null -ne $enable -and $enable.Success -eq $true) 'enable reported success'
    Assert ($enable.Status.State -eq 'Night') 'status is Night after enable'
    $night = $enable.Status.NightPlanId
    Assert ($null -ne $night -and $night -ne $original) 'night plan id differs from original'
    Assert ([E2ENative]::Active() -eq $night) 'night plan is active in OS'
    Assert ([E2ENative]::Ac($night, $true) -eq 10) 'night AC video timeout is 10s'
    Assert ([E2ENative]::Ac($night, $false) -eq 0) 'night AC sleep timeout is 0'
    Assert ([E2ENative]::Dc($night, $true) -eq $origDcVideo -and [E2ENative]::Dc($night, $false) -eq $origDcSleep) 'night DC values match original'
    Assert (Test-Path $statePath) 'state file exists while night active'
    $stateSaved = $true

    $status = Invoke-Cli @('status') 0 'status-in-night' $envMap
    Assert ($null -ne $status -and $status.State -eq 'Night') 'fresh process status is Night'

    $recover = Invoke-Cli @('recover') 0 'recover-crash-equivalent' $envMap
    Assert ($recover.Success -eq $true) 'recover succeeded'
    Assert ([E2ENative]::Active() -eq $original) 'original plan active after recover'
    Assert (-not ([E2ENative]::List() -contains $night)) 'night plan deleted by recover'
    Assert (-not (Test-Path $statePath)) 'state file removed after recover'
    $night = $null

    $enable2 = Invoke-Cli @('enable') 0 'enable-2' $envMap
    Assert ($enable2.Success -eq $true) 'second enable succeeded'
    $night = $enable2.Status.NightPlanId
    if ($external) {
        $rc = [E2ENative]::SetActive($external)
        Log "manual external activate rc=$rc external=$external"
        $disable = Invoke-Cli @('disable') 1 'disable-with-external-active' $envMap
        Assert ($null -ne $disable -and $disable.Success -eq $false) 'disable fails on external active plan'
        Assert ($disable.ErrorKind -eq 'ExternalPlanChange') 'error kind is ExternalPlanChange'
        Assert ([E2ENative]::Active() -eq $external) 'external plan was not switched away'
        $recover2 = Invoke-Cli @('recover') 0 'recover-external' $envMap
        Assert ($recover2.Success -eq $true) 'recover after external change succeeded'
        Assert ([E2ENative]::Active() -eq $external) 'external plan still active after recover'
        Assert (-not ([E2ENative]::List() -contains $night)) 'owned night plan removed'
        $night = $null
    } else {
        Log "SKIP external-change test: no second plan"
    }
} finally {
    [E2ENative]::SetActive($original) | Out-Null
    foreach ($p in [E2ENative]::List()) {
        if ($p -ne $original -and $p -ne $external -and ($plansBefore -notcontains $p)) {
            Log "cleanup unknown plan $p rc=$([E2ENative]::Delete($p))"
        }
    }
    if (Test-Path $statePath) { Remove-Item -Force $statePath }
}

# Corrupt state must be detected without changing the plan.
$corruptPath = Join-Path $env:TEMP ("nightshift-e2e-corrupt-" + [guid]::NewGuid().ToString('N') + ".json")
Set-Content -Path $corruptPath -Value '{ not json' -Encoding UTF8
$activeBeforeCorrupt = [E2ENative]::Active()
$corruptStatus = Invoke-Cli @('status') 1 'corrupt-status' @{ NIGHTSHIFT_STATE_FILE = $corruptPath }
Assert ($null -ne $corruptStatus -and $corruptStatus.State -eq 'RecoveryRequired') 'corrupt state reports RecoveryRequired'
Assert ([E2ENative]::Active() -eq $activeBeforeCorrupt) 'corrupt state did not change active plan'
$corruptRecover = Invoke-Cli @('recover') 1 'corrupt-recover' @{ NIGHTSHIFT_STATE_FILE = $corruptPath }
Assert ($null -ne $corruptRecover -and $corruptRecover.Success -eq $false) 'recover refuses to guess with corrupt state'
Assert ([E2ENative]::Active() -eq $activeBeforeCorrupt) 'corrupt recover did not change active plan'

$final = [E2ENative]::Active()
$plansAfter = [E2ENative]::List()
Assert ($final -eq $original) 'original plan active at end'
Assert ([E2ENative]::Ac($original, $true) -eq $origAcVideo) 'original AC video unchanged'
Assert ([E2ENative]::Ac($original, $false) -eq $origAcSleep) 'original AC sleep unchanged'
Assert ([E2ENative]::Dc($original, $true) -eq $origDcVideo) 'original DC video unchanged'
Assert ([E2ENative]::Dc($original, $false) -eq $origDcSleep) 'original DC sleep unchanged'
Assert ($external -eq $null -or ($plansAfter -contains $external)) 'external plan preserved'
$extra = @($plansAfter | Where-Object { $plansBefore -notcontains $_ })
Assert ($extra.Count -eq 0) ("no leftover plans: " + ($extra -join ','))

Log "RESULT passes=$passes failures=$($failures.Count)"
if ($failures.Count -gt 0) {
    Log ("FAILURES: " + ($failures -join '; '))
    Write-Host "E2E failed: $($failures -join '; ')"
    exit 1
}
Write-Host "E2E passed ($passes checks)"
