<#
.SYNOPSIS
Builds Quality, starts a test copy of the game and runs commands or automatic tests in it. The game runs on a hidden desktop, so it never covers your screen or takes your mouse.
.EXAMPLE
tools\run-tests.ps1 -Game "D:\EM26 test"
.EXAMPLE
tools\run-tests.ps1 -Game "D:\EM26 test" -Games 4
Shares the tests between four games at once, which is about four times as fast. Each one needs about 3 GB of memory.
.EXAMPLE
tools\run-tests.ps1 -Game "D:\EM26 test" -Commands "test cheats; test menu" -NoBuild -KeepOpen
.EXAMPLE
tools\run-tests.ps1 -Game "D:\EM26 test" -Mods "template\MyMod" -Commands "test my mod"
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
    [switch]$KeepOpen,
    # Start the game on your own desktop instead, minimised. It covers the screen for a few seconds first.
    [switch]$Show,
    # How many games share the tests. The extra ones live in a _workers folder in the copy, and use its game data.
    [ValidateRange(1, 8)][int]$Games = 1,
    # Extra mod folders, each with one .csproj.
    [string[]]$Mods
)
$ErrorActionPreference = 'Stop'
$Commands = @($Commands -split ';' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$Game = (Resolve-Path $Game).Path
$exe = Join-Path $Game 'EsportsManager.exe'; $loader = Join-Path $Game 'BepInEx'; $source = Join-Path $PSScriptRoot '..\src'
$builtIn = 'QualityLib', 'Quality', 'QualityLib.TestTools'
if (-not (Test-Path $exe)) { throw "There is no EsportsManager.exe in $Game" }
if (Test-Path (Join-Path $Game '..\..\appmanifest_2749950.acf')) { throw 'That is the installed game. Use a separate copy, so your careers stay safe.' }


. (Join-Path $PSScriptRoot 'hidden-desktop.ps1')
function Start-Copy($Exe) {
    if (-not $Show) { return Start-HiddenGame $Exe }
    $folder = Split-Path $Exe
    Start-Process $Exe -WorkingDirectory $folder -WindowStyle Minimized -ArgumentList '-logFile', "`"$folder\test-player.log`"" -PassThru
}
function Get-Copy { Get-Process EsportsManager -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } }
function Close-Copy { Get-Copy | Stop-HiddenGame }

function Assert-TestResults($Lines, $Commands) {
    # Only the "tests" command lists names. Other commands can print indented lines too.
    $names = [Collections.Generic.HashSet[string]]::new()
    $listing = $false
    foreach ($line in $Lines) {
        if ($listing -and $line.StartsWith('  ')) { [void]$names.Add($line.Substring(2)) }
        else { $listing = $line -eq '> tests' }
    }
    if (-not $names.Count) { throw 'The games did not list any tests.' }

    # Overlapping prefixes share a claim, so expect each full name once.
    $counts = [Collections.Generic.Dictionary[string,int]]::new()
    foreach ($command in $Commands) {
        $prefix = $command.Substring(4).Trim() -replace ' +', ' '
        $found = $false
        foreach ($name in $names) {
            if ($prefix -ceq 'all' -or $name.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
                $counts[$name] = 0
                $found = $true
            }
        }
        if (-not $found) { throw "No test starts with '$prefix'." }
    }
    foreach ($line in $Lines) {
        if ($line -match '^(PASS|FAIL|SKIP) (.+?), \d+[.,]\d+s($|: )' -and $counts.ContainsKey($Matches[2])) { $counts[$Matches[2]]++ }
    }
    $wrong = foreach ($name in $counts.Keys) {
        if ($counts[$name] -ne 1) { "Expected one result for '$name', got $($counts[$name])." }
    }
    if ($wrong) { throw ($wrong -join [Environment]::NewLine) }
}

$projects = foreach ($folder in $Mods) {
    $files = @(Get-ChildItem -LiteralPath $folder -Filter '*.csproj' -File)
    if ($files.Count -ne 1) { throw "Expected one .csproj in $folder, found $($files.Count)." }
    $files[0].FullName
}

if (-not $NoBuild) {
    foreach ($mod in 'Quality', 'QualityLib.TestTools') {
        $result = dotnet build (Join-Path $source $mod) -c Release -v q -nologo "-p:Loader=$Game"
        if ($LASTEXITCODE) { $result | Select-String 'error' | Select-Object -Unique -First 10 | ForEach-Object { $_.Line }; throw "$mod did not build" }
    }
    Close-Copy
    foreach ($mod in $builtIn) {
        New-Item -ItemType Directory (Join-Path $loader "plugins\$mod") -Force | Out-Null
        Copy-Item (Join-Path $source "$mod\bin\Release\net6.0\$mod.dll") (Join-Path $loader "plugins\$mod") -Force
        if (Test-Path (Join-Path $source "$mod\translations")) { robocopy (Join-Path $source "$mod\translations") (Join-Path $loader "plugins\$mod\translations") *.po /MIR /NFL /NDL /NJH /NJS /NP | Out-Null }
    }
}
foreach ($mod in $builtIn) { if (-not (Test-Path (Join-Path $loader "plugins\$mod\$mod.dll"))) { throw "$mod is not installed in the copy. Run without -NoBuild." } }

# The template builds against the DLLs just installed and copies itself into Game.
$properties = '-p:Configuration=Release', "-p:Game=$Game", "-p:Loader=$Game", '-p:BuildTests=true'
$extraMods = @()
foreach ($project in $projects) {
    $result = dotnet msbuild $project -nologo @properties '-getProperty:AssemblyName,TargetPath'
    if ($LASTEXITCODE) { $result; throw "Could not read $project" }
    $build = ($result | ConvertFrom-Json).Properties
    $mod = $build.AssemblyName
    if (-not $mod -or -not $build.TargetPath) { throw "Could not find the output DLL for $project" }
    if ($mod -in $builtIn -or $mod -in $extraMods) { throw "Another mod already uses the assembly name $mod." }
    $extraMods += $mod
    $destination = Join-Path $loader "plugins\$mod"
    if (-not $NoBuild) {
        $result = dotnet build $project -v q -nologo @properties
        if ($LASTEXITCODE) { $result; throw "$mod did not build" }
        if ($build.TargetPath -ne "$destination\$mod.dll") {
            New-Item -ItemType Directory $destination -Force | Out-Null
            Copy-Item -LiteralPath $build.TargetPath "$destination\$mod.dll" -Force
        }
        $texts = Join-Path (Split-Path $build.TargetPath) 'translations'
        if ((Test-Path -LiteralPath $texts) -and $texts -ne "$destination\translations") { robocopy $texts "$destination\translations" *.po /MIR /NFL /NDL /NJH /NJS /NP | Out-Null }
    }
    if (-not (Test-Path -LiteralPath "$destination\$mod.dll" -PathType Leaf)) { throw "$mod is not installed in the copy. Run without -NoBuild." }
}

if ($Games -gt 1) {
    if (@($Commands -notlike 'test*').Count) { throw 'With more than one game, only tests can run.' }
    $workers = Join-Path $Game '_workers'; $shared = Join-Path $workers 'shared'
    New-Item -ItemType Directory $workers -Force | Out-Null
    # The times of the last run stay in shared-last, so the slowest tests can start first.
    if (Test-Path $shared) { Remove-Item "$shared-last" -Recurse -Force -ErrorAction SilentlyContinue; Rename-Item $shared 'shared-last' }
    New-Item -ItemType Directory $shared | Out-Null
    $folders = 1..$Games | ForEach-Object { Join-Path $workers $_ }
    $running = foreach ($folder in $folders) {
        New-Item -ItemType Directory $folder -Force | Out-Null
        if (-not (Test-Path "$folder\EsportsManager_Data")) { New-Item -ItemType Junction "$folder\EsportsManager_Data" -Target "$Game\EsportsManager_Data" | Out-Null }
        Get-ChildItem $Game -File | Where-Object { $_.Extension -ne '.log' } | ForEach-Object { if (-not (Test-Path "$folder\$($_.Name)")) { Copy-Item $_.FullName $folder } }
        robocopy $Game $folder /E /XD EsportsManager_Data _workers _dev /XF *.log shot-*.png test-*.txt /NFL /NDL /NJH /NJS /NP | Out-Null
        # The same mods as in the copy: also removes ones that are gone, and copies files that only look unchanged.
        robocopy "$loader\plugins" "$folder\BepInEx\plugins" /MIR /IS /IT /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "Could not copy the mods to $folder" }
        Remove-Item "$folder\BepInEx\test-output.txt" -ErrorAction SilentlyContinue
        [IO.File]::WriteAllLines("$folder\BepInEx\test-commands.txt", [string[]]@('tests'; $Commands | ForEach-Object { "test shared $($shared.Replace(' ', '?')) $($_.Substring(4).Trim())".Trim() }))
        $process = Start-Copy "$folder\EsportsManager.exe"
        $process.PriorityClass = 'BelowNormal'; $process
    }
    $clock = [Diagnostics.Stopwatch]::StartNew(); $problem = $null
    $results = { $folders | ForEach-Object { Get-Content "$_\BepInEx\test-output.txt" -Encoding UTF8 -ErrorAction SilentlyContinue } }
    while (@((& $results) -like 'DONE *').Count -lt $Games -and -not $problem) {
        Start-Sleep -Milliseconds 700
        if ($clock.Elapsed.TotalSeconds -gt $Timeout) { $problem = "Nothing finished within $Timeout seconds" }
        elseif (@($running | Where-Object HasExited).Count) { $problem = "A game closed by itself. See the logs in $workers" }
    }
    $lines = @(& $results); $running | Stop-HiddenGame
    $lines -match '^(PASS|SKIP) '; $lines -match '^FAIL '; $failed = @($lines -match '^FAIL ').Count
    "$(@($lines -match '^PASS ').Count) passed, $(@($lines -match '^SKIP ').Count) skipped, $failed failed in $([int]$clock.Elapsed.TotalSeconds) seconds"
    if ($problem) { throw $problem }
    Assert-TestResults $lines $Commands
    if ($failed -or @($lines -like 'DONE *' -notlike '*, 0 failed,*').Count) { exit 1 }
    exit 0
}

$commandFile = Join-Path $loader 'test-commands.txt'; $output = Join-Path $loader 'test-output.txt'
Remove-Item $commandFile, $output -ErrorAction SilentlyContinue
[IO.File]::WriteAllLines($commandFile, $Commands)
if (-not (Get-Copy)) { Start-Copy $exe | Out-Null }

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
