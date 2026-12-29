param(
    [int]$DurationMinutes = 65,
    [uint32]$OriginalSleepSeconds = 600,
    [string]$LogPath = "$env:TEMP\nightshift-verify.log",
    [string]$MetaPath = "$env:TEMP\nightshift-verify-meta.json"
)

# Verifies the *effects* of the night plan (10s display idle, sleep idle disabled) on the real
# machine without requiring administrator rights. This script uses the same user-level powrprof
# APIs as Nightshift itself; it never creates plans with powercfg /duplicatescheme (that command
# requires elevation), and it restores the input timeout and deletes its own plan in finally.
$ErrorActionPreference = 'Stop'

Add-Type @"
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class VerifyNative {
    public struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
    [StructLayout(LayoutKind.Sequential)] public struct DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS { public IntPtr Callback; public IntPtr Context; }
    [StructLayout(LayoutKind.Sequential)] public struct GUID {
        public uint Data1; public ushort Data2; public ushort Data3;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public byte[] Data4;
    }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public MOUSEINPUT mi; }

    public delegate uint NotifyCallback(IntPtr context, uint type, IntPtr setting);
    static NotifyCallback _cb;
    static IntPtr _cbPtr;
    static DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS _params;
    static Guid _displayGuid = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
    static Guid _acdcGuid = new Guid("5d3e9a59-e9d5-4b00-a6bd-ff34ff516548");
    static IntPtr _displayHandle = IntPtr.Zero;
    static IntPtr _acdcHandle = IntPtr.Zero;
    public static ConcurrentQueue<string> Events = new ConcurrentQueue<string>();

    static uint OnNotify(IntPtr context, uint type, IntPtr setting) {
        try {
            var guid = Marshal.PtrToStructure<Guid>(setting);
            uint len = (uint)Marshal.ReadInt32(setting, 16);
            int data = len >= 4 ? Marshal.ReadInt32(setting, 20) : -999;
            Events.Enqueue(guid.ToString("D") + "|" + type + "|" + data + "|" + len);
        } catch (Exception ex) { Events.Enqueue("ERR|" + ex.Message); }
        return 0;
    }

    public static bool Register() {
        _cb = OnNotify;
        _cbPtr = Marshal.GetFunctionPointerForDelegate(_cb);
        _params.Callback = _cbPtr;
        _params.Context = IntPtr.Zero;
        uint r1 = PowerSettingRegisterNotification(ref _displayGuid, 2, ref _params, out _displayHandle);
        uint r2 = PowerSettingRegisterNotification(ref _acdcGuid, 2, ref _params, out _acdcHandle);
        return r1 == 0 && r2 == 0;
    }

    public static void Unregister() {
        if (_displayHandle != IntPtr.Zero) { PowerSettingUnregisterNotification(_displayHandle); _displayHandle = IntPtr.Zero; }
        if (_acdcHandle != IntPtr.Zero) { PowerSettingUnregisterNotification(_acdcHandle); _acdcHandle = IntPtr.Zero; }
    }

    public static uint IdleSeconds() {
        var lii = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
        if (!GetLastInputInfo(ref lii)) return 999999;
        return (uint)(unchecked((int)Environment.TickCount - (int)lii.dwTime) / 1000);
    }

    public static bool NudgeMouse() {
        var inputs = new INPUT[2];
        inputs[0].type = 0;
        inputs[0].mi.dx = 1; inputs[0].mi.dy = 0; inputs[0].mi.dwFlags = 0x0001;
        inputs[1].type = 0;
        inputs[1].mi.dx = -1; inputs[1].mi.dy = 0; inputs[1].mi.dwFlags = 0x0001;
        return SendInput(2, inputs, Marshal.SizeOf(typeof(INPUT))) == 2;
    }

    // ---- powrprof: active scheme, duplicate, AC values, activation, deletion ----
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr activeGuid);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid schemeGuid);
    [DllImport("powrprof.dll")] static extern uint PowerDeleteScheme(IntPtr root, ref Guid schemeGuid);
    [DllImport("powrprof.dll")] static extern uint PowerDuplicateScheme(IntPtr root, ref Guid sourceGuid, ref IntPtr newGuid);
    [DllImport("powrprof.dll")] static extern uint PowerWriteFriendlyName(IntPtr root, ref Guid schemeGuid, IntPtr sub, IntPtr setting, byte[] buffer, uint size);
    [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid schemeGuid, ref Guid sub, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, ref Guid schemeGuid, ref Guid sub, ref Guid setting, out uint value);

    static Guid SubVideo = new Guid("7516b95f-f776-4464-8c53-06167f40cc99");
    static Guid SetVideo = new Guid("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");
    static Guid SubSleep = new Guid("238c9fa8-0aad-41ed-83f4-97be242c8f20");
    static Guid SetSleep = new Guid("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");

    public static string ActiveGuid() {
        IntPtr ptr; if (PowerGetActiveScheme(IntPtr.Zero, out ptr) != 0) return null;
        try { return Marshal.PtrToStructure<Guid>(ptr).ToString("D"); }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    public static uint ReadAc(string scheme, string kind) {
        var g = Guid.Parse(scheme); Guid s = kind == "video" ? SubVideo : SubSleep; Guid t = kind == "video" ? SetVideo : SetSleep;
        uint v; if (PowerReadACValueIndex(IntPtr.Zero, ref g, ref s, ref t, out v) != 0) return 0xFFFFFFFF;
        return v;
    }

    public static uint SetAc(string scheme, string kind, uint value) {
        var g = Guid.Parse(scheme); Guid s = kind == "video" ? SubVideo : SubSleep; Guid t = kind == "video" ? SetVideo : SetSleep;
        return PowerWriteACValueIndex(IntPtr.Zero, ref g, ref s, ref t, value);
    }

    // Duplicates source into exactly newGuid (caller chooses the GUID). Returns the Win32 error code.
    public static uint Duplicate(string source, string newGuid, string name) {
        var src = Guid.Parse(source);
        var dest = Marshal.AllocHGlobal(16);
        try {
            Marshal.StructureToPtr(Guid.Parse(newGuid), dest, false);
            uint rc = PowerDuplicateScheme(IntPtr.Zero, ref src, ref dest);
            if (rc != 0) return rc;
            var dst = Guid.Parse(newGuid);
            var bytes = Encoding.Unicode.GetBytes(name + "\0");
            return PowerWriteFriendlyName(IntPtr.Zero, ref dst, IntPtr.Zero, IntPtr.Zero, bytes, (uint)bytes.Length);
        } finally {
            Marshal.FreeHGlobal(dest);
        }
    }

    public static uint SetActive(string scheme) {
        var g = Guid.Parse(scheme);
        return PowerSetActiveScheme(IntPtr.Zero, ref g);
    }

    public static uint Delete(string scheme) {
        var g = Guid.Parse(scheme);
        return PowerDeleteScheme(IntPtr.Zero, ref g);
    }

    public static Guid[] ListSchemes() {
        var list = new List<Guid>();
        var buffer = Marshal.AllocHGlobal(16);
        try {
            for (uint i = 0; ; i++) {
                uint size = 16;
                uint rc = PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 16, i, buffer, ref size);
                if (rc == 259) break;
                if (rc != 0) break;
                list.Add(Marshal.PtrToStructure<Guid>(buffer));
            }
        } finally { Marshal.FreeHGlobal(buffer); }
        return list.ToArray();
    }

    [DllImport("powrprof.dll")]
    static extern uint PowerEnumerate(IntPtr root, IntPtr scheme, IntPtr sub, uint accessFlags, uint index, IntPtr buffer, ref uint size);

    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
    [DllImport("powrprof.dll")] static extern uint PowerSettingRegisterNotification(ref Guid settingGuid, uint flags, ref DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS recipient, out IntPtr handle);
    [DllImport("powrprof.dll")] static extern uint PowerSettingUnregisterNotification(IntPtr handle);
    [DllImport("user32.dll")] static extern uint SendInput(uint count, INPUT[] inputs, int size);
}
"@

$log = [System.Collections.Generic.List[string]]::new()
function Log([string]$m) {
    $line = "{0:yyyy-MM-dd HH:mm:ss.fff} {1}" -f (Get-Date), $m
    $log.Add($line)
    Add-Content -Path $LogPath -Value $line -Encoding UTF8
}

function New-GuidString { return [guid]::NewGuid().ToString('D') }

Set-Content -Path $LogPath -Value "" -Encoding UTF8
$originalGuid = [VerifyNative]::ActiveGuid()
$originalVideo = [VerifyNative]::ReadAc($originalGuid, 'video')
$originalSleep = [VerifyNative]::ReadAc($originalGuid, 'sleep')
$sourceGuid = New-GuidString
$nightGuid = New-GuidString
$meta = [ordered]@{
    startedAt = (Get-Date).ToString('o')
    original = $originalGuid
    source = $sourceGuid
    night = $nightGuid
    host = $env:COMPUTERNAME
    user = [Environment]::UserName
    os = (Get-CimInstance Win32_OperatingSystem).Caption
    originalVideoAc = $originalVideo
    originalSleepAc = $originalSleep
}
$meta | ConvertTo-Json | Set-Content -Path $MetaPath -Encoding UTF8

Log "start: original=$originalGuid source=$sourceGuid night=$nightGuid durationMin=$DurationMinutes os=$((Get-CimInstance Win32_OperatingSystem).Caption)"
Log "before: original videoAc=$originalVideo sleepAc=$originalSleep"

$sourceCreated = $false
$nightCreated = $false
try {
    # 1) Source plan is a duplicate of the user's plan but with a deliberately short sleep timeout,
    #    so that a test process exceeding it proves the night plan actually suppresses sleep.
    $rc = [VerifyNative]::Duplicate($originalGuid, $sourceGuid, 'Nightshift Verify Source')
    if ($rc -ne 0) { throw "duplicate source failed rc=$rc" }
    $sourceCreated = $true
    $rc = [VerifyNative]::SetAc($sourceGuid, 'sleep', $OriginalSleepSeconds)
    if ($rc -ne 0) { throw "set source sleep failed rc=$rc" }
    $rc = [VerifyNative]::SetAc($sourceGuid, 'video', 60)
    if ($rc -ne 0) { throw "set source video failed rc=$rc" }
    Log "source ready: videoAc=$([VerifyNative]::ReadAc($sourceGuid,'video')) sleepAc=$([VerifyNative]::ReadAc($sourceGuid,'sleep'))"

    # 2) Night plan duplicates the source and changes ONLY the AC display (10) and sleep (0) timeouts.
    $rc = [VerifyNative]::Duplicate($sourceGuid, $nightGuid, 'Nightshift Verify Night')
    if ($rc -ne 0) { throw "duplicate night failed rc=$rc" }
    $nightCreated = $true
    foreach ($pair in @(@('video', 10), @('sleep', 0))) {
        $rc = [VerifyNative]::SetAc($nightGuid, $pair[0], [uint32]$pair[1])
        if ($rc -ne 0) { throw "set night $($pair[0]) failed rc=$rc" }
    }
    $nv = [VerifyNative]::ReadAc($nightGuid, 'video'); $ns = [VerifyNative]::ReadAc($nightGuid, 'sleep')
    Log "night ready: videoAc=$nv sleepAc=$ns"
    if ($nv -ne 10 -or $ns -ne 0) { throw "night values wrong videoAc=$nv sleepAc=$ns" }

    $rc = [VerifyNative]::SetActive($nightGuid)
    if ($rc -ne 0) { throw "setactive night failed rc=$rc" }
    if ([VerifyNative]::ActiveGuid() -ne $nightGuid) { throw "night plan did not become active" }
    Log "night active"

    if (-not [VerifyNative]::Register()) { Log "ERROR register notifications failed" }
    $start = Get-Date
    $end = $start.AddMinutes($DurationMinutes)
    $lastHeartbeat = $start
    $sawDisplayOff = $false
    $nudgeSent = $false
    $nudgedAt = $null
    $sawDisplayOnAfterNudge = $false
    $offAt = $null
    $displayOffEvents = 0
    $displayOnEvents = 0
    $lastTick = Get-Date
    while ((Get-Date) -lt $end) {
        $ev = $null
        while ([VerifyNative]::Events.TryDequeue([ref]$ev)) {
            $now = Get-Date
            $idle = [VerifyNative]::IdleSeconds()
            $parts = $ev -split '\|'
            if ($ev -like '6fe69556-*') {
                $state = $parts[2]
                $label = switch ($state) { '0' { 'displayOff' } '1' { 'displayOn' } '2' { 'displayDimmed' } default { "displayState=$state" } }
                Log "EVENT $label idle=$idle len=$($parts[3])"
                if ($state -eq '0') {
                    $displayOffEvents++
                    $sawDisplayOff = $true
                    if ($null -eq $offAt) { $offAt = $now }
                    if (-not $nudgeSent) {
                        Start-Sleep -Seconds 1
                        $nudgeSent = $true
                        $nudgedAt = Get-Date
                        $nudged = [VerifyNative]::NudgeMouse()
                        Log "wake nudge sent=$nudged"
                    }
                } elseif ($state -eq '1') {
                    $displayOnEvents++
                    if ($nudgeSent -and $nudgedAt -ne $null -and $now -gt $nudgedAt) {
                        $sawDisplayOnAfterNudge = $true
                    }
                }
            } elseif ($ev -like '5d3e9a59-*') {
                $state = $parts[2]
                Log "EVENT powerSource=$state (0=AC 1=DC)"
            } else {
                Log "EVENT raw=$ev"
            }
        }
        $now = Get-Date
        if (($now - $lastTick).TotalSeconds -gt 15) {
            Log "GAP $([math]::Round(($now - $lastTick).TotalSeconds,1))s between ticks (sleep/suspend suspected)"
        }
        $lastTick = $now
        $active = [VerifyNative]::ActiveGuid()
        if ($active -ne $nightGuid) { Log "ERROR active changed to $active"; break }
        if (($now - $lastHeartbeat).TotalSeconds -ge 60) {
            $lastHeartbeat = $now
            $elapsed = [math]::Round(($now - $start).TotalMinutes, 1)
            Log "heartbeat elapsedMin=$elapsed active=$active videoAc=$([VerifyNative]::ReadAc($nightGuid,'video')) sleepAc=$([VerifyNative]::ReadAc($nightGuid,'sleep'))"
        }
        Start-Sleep -Milliseconds 250
    }
    Log "monitor finished: displayOffSeen=$sawDisplayOff displayOffEvents=$displayOffEvents displayOnEvents=$displayOnEvents nudgeSent=$nudgeSent displayOnAfterNudge=$sawDisplayOnAfterNudge displayOffAt=$offAt"
} finally {
    [VerifyNative]::Unregister()
    if ($nightCreated) {
        $rc = [VerifyNative]::SetActive($originalGuid)
        Log ([string]::Format("restore original rc={0} active={1}", $rc, [VerifyNative]::ActiveGuid()))
        $rc = [VerifyNative]::Delete($nightGuid)
        Log "delete night rc=$rc"
    }
    if ($sourceCreated) {
        $rc = [VerifyNative]::Delete($sourceGuid)
        Log "delete source rc=$rc"
    }
    Log "final active=$([VerifyNative]::ActiveGuid()) schemes=$(([VerifyNative]::ListSchemes() | ForEach-Object { $_.ToString('D') }) -join ',')"
}

