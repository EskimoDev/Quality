<#
.SYNOPSIS
Builds Quality, starts a test copy of the game and runs commands or automatic tests in it. The game stays minimised.
.EXAMPLE
tools\run-tests.ps1 -Game "D:\EM26 test"
.EXAMPLE
tools\run-tests.ps1 -Game "D:\EM26 test" -Commands "test cheats; test menu" -NoBuild -KeepOpen
#>
param(
    # A separate copy of the game with a mod loader, started at least once. Never the game you play.
    [Parameter(Mandatory)][string]$Game,
    # Lines for test-commands.txt, also separated by ;. "test" runs every automatic test.
    [string[]]$Commands = @('test'),
    # Longest time to wait for all of them, in seconds.
    [int]$Timeout = 600,
    # Use the DLLs that are already in the copy.
    [switch]$NoBuild,
    # Leave the game running, so the next run starts straight away.
    [switch]$KeepOpen
)
$ErrorActionPreference = 'Stop'
$Commands = @($Commands -split ';' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$Game = (Resolve-Path $Game).Path
$exe = Join-Path $Game 'EsportsManager.exe'; $loader = Join-Path $Game 'BepInEx'; $source = Join-Path $PSScriptRoot '..\src'
$mods = 'QualityLib', 'Quality', 'QualityLib.TestTools'
if (-not (Test-Path $exe)) { throw "There is no EsportsManager.exe in $Game" }
if (Test-Path (Join-Path $Game '..\..\appmanifest_2749950.acf')) { throw 'That is the installed game. Use a separate copy, so your careers stay safe.' }

function Get-Copy { Get-Process EsportsManager -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } }
function Close-Copy { Get-Copy | ForEach-Object { [void]$_.CloseMainWindow(); if (-not $_.WaitForExit(20000)) { $_.Kill(); $_.WaitForExit() } } }

if (-not $NoBuild) {
    foreach ($mod in 'Quality', 'QualityLib.TestTools') {
        $result = dotnet build (Join-Path $source $mod) -c Release -v q -nologo "-p:Loader=$Game"
        if ($LASTEXITCODE) { $result | Select-String 'error' | Select-Object -Unique -First 10 | ForEach-Object { $_.Line }; throw "$mod did not build" }
    }
    Close-Copy
    foreach ($mod in $mods) {
        New-Item -ItemType Directory (Join-Path $loader "plugins\$mod") -Force | Out-Null
        Copy-Item (Join-Path $source "$mod\bin\Release\net6.0\$mod.dll") (Join-Path $loader "plugins\$mod") -Force
    }
}
foreach ($mod in $mods) { if (-not (Test-Path (Join-Path $loader "plugins\$mod\$mod.dll"))) { throw "$mod is not installed in the copy. Run without -NoBuild." } }

$commandFile = Join-Path $loader 'test-commands.txt'; $output = Join-Path $loader 'test-output.txt'
Remove-Item $commandFile, $output -ErrorAction SilentlyContinue
[IO.File]::WriteAllLines($commandFile, $Commands)
if (-not (Get-Copy)) { Start-Process $exe -WorkingDirectory $Game -WindowStyle Minimized -ArgumentList '-logFile', "`"$Game\test-player.log`"" | Out-Null }

# Print each line as it arrives, until the one that says everything is done.
$shown = 0; $done = $null; $clock = [Diagnostics.Stopwatch]::StartNew()
while (-not $done) {
    Start-Sleep -Milliseconds 500
    if (Test-Path $output) {
        $stream = [IO.File]::Open($output, 'Open', 'Read', 'ReadWrite'); $reader = New-Object IO.StreamReader($stream); $text = $reader.ReadToEnd(); $reader.Close()
        $lines = @($text.Substring(0, $text.LastIndexOf("`n") + 1) -split "`n" | Where-Object { $_ })
        $lines | Select-Object -Skip $shown; $shown = $lines.Count
        $done = $lines | Where-Object { $_ -like 'DONE *' } | Select-Object -Last 1
    }
    if (-not $done -and $clock.Elapsed.TotalSeconds -gt $Timeout) { Close-Copy; throw "Nothing finished within $Timeout seconds" }
    if (-not $done -and $clock.Elapsed.TotalSeconds -gt 10 -and -not (Get-Copy)) { throw "The game closed by itself. See $loader\LogOutput.log and $Game\test-player.log" }
}
if (-not $KeepOpen) { Close-Copy }
if ($done -notlike '*, 0 failed,*') { exit 1 }
