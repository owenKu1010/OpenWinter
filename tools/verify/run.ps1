# L line: run the client from source against the live 507 module, in a throwaway user folder.
#   powershell -ExecutionPolicy Bypass -File tools\verify\run.ps1 [-Name chargen] [-Out <dir>] [-Prepare] [-TimeoutSec 600] [-ClientArgs "--capture-verify {out} --verify-race 6 --verify-class 4 --verify-xp 1000"]
# -Prepare builds the client (Debug) and imports the Godot project first (needed once per HEAD).
# {out} in -ClientArgs is the folder for the shots. Exit code: the client's, 124 on timeout, 97 when a guard stops it.
param(
    [string]$Name = 'chargen',
    [string]$Out = '',
    [string]$Module = 'PRC8_Tester_507Classes.mod',
    [string]$ClientArgs = '--capture-verify {out} --verify-race 6 --verify-class 4 --verify-xp 1000',
    [string]$Resolution = '1600x900',
    [int]$TimeoutSec = 600,
    [switch]$Prepare
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$ow = Split-Path $repo -Parent
$godotDir = Get-ChildItem "$ow\godot" -Directory | Where-Object { $_.Name -like 'Godot_v4*_mono_win64' } | Select-Object -First 1
$godot = (Get-ChildItem $godotDir.FullName -Filter '*_console.exe' | Select-Object -First 1).FullName
$docs = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Neverwinter Nights'

# The sandbox sits on the same drive as Documents: content is hard-linked, not copied (and never a junction, so
# deleting the sandbox cannot reach the real files).
$box = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Temp\ow-verify'
$user = "$box\user"
if (-not $Out) { $Out = "$repo\out\verify\$Name-$(Get-Date -Format 'MMdd-HHmmss')" }
# One client at a time: a windowed Godot (the bare project manager, no arguments, does not count), the released client or the original game stops us.
$busy = Get-CimInstance Win32_Process | Where-Object {
    ($_.Name -like 'Godot_v4*' -and $_.CommandLine -notmatch '--headless' -and $_.CommandLine -notmatch '^\s*"[^"]*"\s*$') -or $_.Name -in 'OpenWinter.exe', 'nwmain.exe' }
if ($busy) { Write-Output "GUARD: another client is running: $($busy.ProcessId -join ', ')"; exit 97 }

New-Item -ItemType Directory -Force $Out, "$box\config", "$box\appdata", "$box\localappdata", "$box\userdata", "$user\modules", "$user\localvault", "$user\saves" | Out-Null

Add-Type -Namespace OwVerify -Name Native -MemberDefinition '[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool CreateHardLink(string link, string target, IntPtr sa);'
if (-not (Test-Path "$user\hak\.copies")) { Remove-Item "$user\hak" -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force "$user\hak" | Out-Null; New-Item "$user\hak\.copies" -ItemType File | Out-Null }   # one-time: drop old hard links
foreach ($sub in 'hak', 'tlk', 'override', 'development', 'portraits') {
    $src = "$docs\$sub"
    if (-not (Test-Path $src)) { continue }
    foreach ($f in Get-ChildItem $src -Recurse -File) {
        $dst = "$user\$sub" + $f.FullName.Substring($src.Length)
        $cur = Get-Item -LiteralPath $dst -ErrorAction SilentlyContinue
        if ($cur -and $cur.Length -eq $f.Length -and $cur.LastWriteTimeUtc -eq $f.LastWriteTimeUtc) { continue }
        if ($cur) { [IO.File]::Delete($dst) }
        [IO.Directory]::CreateDirectory((Split-Path $dst -Parent)) | Out-Null
        # hak files are real copies: a hard link would hold the real hak open and block the build that rewrites it
        # tlk too: a build that rewrites the real tlk in place would change a hard link under the running client
        if ($sub -eq 'hak' -or $sub -eq 'tlk' -or -not [OwVerify.Native]::CreateHardLink($dst, $f.FullName, [IntPtr]::Zero)) { Copy-Item -LiteralPath $f.FullName $dst }
    }
}
Copy-Item "$docs\modules\$Module" "$user\modules\$Module" -Force   # a real copy
foreach ($ini in 'nwn.ini', 'nwnplayer.ini', 'userpatch.ini') { if (Test-Path "$docs\$ini") { Copy-Item "$docs\$ini" "$user\$ini" -Force } }

$game = (Get-Content "$repo\config\local.json" -Raw | ConvertFrom-Json).gameRoot
$json = @{ gameRoot = $game; userRoot = $user.Replace('\', '/'); language = 'cn' } | ConvertTo-Json
[IO.File]::WriteAllText("$box\config\local.json", $json)   # writes then go to $box\userdata

$env:DOTNET_ROOT = "$ow\dotnet"
$env:PATH = "$ow\dotnet;$env:PATH"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
Set-Location $repo

if ($Prepare) {
    # The build keeps the real profile (NuGet); only Godot runs in the sandbox.
    & "$ow\dotnet\dotnet.exe" build client\OpenWinter.Client.csproj -c Debug -m:2 -nodeReuse:false > "$Out\build.log"
    if ($LASTEXITCODE) { Write-Output "BUILD FAILED ($LASTEXITCODE): $Out\build.log"; exit $LASTEXITCODE }
}


$env:APPDATA = "$box\appdata"
$env:LOCALAPPDATA = "$box\localappdata"
$env:OPENWINTER_CONFIG = "$box\config\local.json"

if ($Prepare) {
    $p = Start-Process $godot -ArgumentList '--headless', '--path', 'client', '--import' -NoNewWindow -PassThru -RedirectStandardOutput "$Out\import.log" -RedirectStandardError "$Out\import.err.log"
    $null = $p.Handle
    if (-not $p.WaitForExit(600000)) { taskkill /PID $p.Id /T /F | Out-Null; Write-Output 'IMPORT TIMEOUT'; exit 124 }
    Write-Output "import exit $($p.ExitCode)"
}

$argLine = "--path client --resolution $Resolution --audio-driver Dummy -- --module `"$user\modules\$Module`" " + $ClientArgs.Replace('{out}', "`"$Out`"")
$sw = [Diagnostics.Stopwatch]::StartNew()
$p = Start-Process $godot -ArgumentList $argLine -NoNewWindow -PassThru -RedirectStandardOutput "$Out\client.log" -RedirectStandardError "$Out\client.err.log"
$null = $p.Handle
$code = 124
if ($p.WaitForExit($TimeoutSec * 1000)) { $code = $p.ExitCode } else { taskkill /PID $p.Id /T /F | Out-Null }
$shots = @(Get-ChildItem $Out -Filter *.png).Count
$errors = @(Select-String -Path "$Out\client.log", "$Out\client.err.log" -Pattern 'ERROR|Exception' -ErrorAction SilentlyContinue).Count
Write-Output "exit $code  seconds $([int]$sw.Elapsed.TotalSeconds)  shots $shots  error lines $errors"
Write-Output "out $Out"
exit $code
