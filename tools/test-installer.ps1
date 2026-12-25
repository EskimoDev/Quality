# Tests the installer on made-up game folders in the temporary folder. It needs no game, and never looks at the real one.
# Example: tools\test-installer.ps1 -Installer dist\Quality-Installer-0.13.0.exe
# Downloads EM26 ModKit from its author's release page, unless -ModKit names the zip.
# The four parts don't depend on each other, so they run at the same time. -Part runs one of them.
param([Parameter(Mandatory)] [string] $Installer, [string] $ModKit, [ValidateRange(0, 4)] [int] $Part = 0)
$ErrorActionPreference = 'Stop'
if (!$Part) {
    $options = '-NoProfile -ExecutionPolicy Bypass -File "{0}" -Installer "{1}"' -f $PSCommandPath, (Resolve-Path $Installer).Path
    if ($ModKit) { $options += ' -ModKit "{0}"' -f (Resolve-Path $ModKit).Path }
    $runs = 1..4 | ForEach-Object {
        $start = New-Object Diagnostics.ProcessStartInfo 'powershell.exe', "$options -Part $_"
        $start.UseShellExecute = $false; $start.RedirectStandardOutput = $true
        $process = [Diagnostics.Process]::Start($start)
        [pscustomobject]@{ Process = $process; Text = $process.StandardOutput.ReadToEndAsync() }
    }
    $lines = @($runs | ForEach-Object { $_.Text.Result; $_.Process.WaitForExit() } | ForEach-Object { $_ -split "`r?`n" } | Where-Object { $_ })
    $lines
    $good = @($runs | Where-Object { $_.Process.ExitCode }).Count -eq 0
    Write-Output "$(@($lines -match '^PASS').Count) passed, $(if ($good) { 'none' } else { "$(@($lines -match '^FAIL').Count)" }) failed"
    exit [int](!$good)
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$work = Join-Path ([IO.Path]::GetTempPath()) ('quality-installer-test-' + [guid]::NewGuid().ToString('N'))
$alone = "$work\alone"; $beside = "$work\beside"
New-Item -ItemType Directory $alone, $beside | Out-Null
Copy-Item $Installer "$alone\installer.exe"; Copy-Item $Installer "$beside\installer.exe"
$script:failed = 0; $script:count = 0

function Check([string] $name, [bool] $ok, $detail = '') {
    if ($ok) { Write-Output "PASS  $name" } else { $script:failed++; Write-Output "FAIL  $name  $detail" }
}
function New-Game {
    $script:count++; $game = "$work\game$script:count with a space"
    New-Item -ItemType Directory "$game\EsportsManager_Data" | Out-Null
    [IO.File]::WriteAllText("$game\EsportsManager.exe", 'not a game'); [IO.File]::WriteAllText("$game\EsportsManager_Data\data", 'data')
    $game
}
function Add-File([string] $file, [string] $text) { New-Item -ItemType Directory -Force (Split-Path $file) | Out-Null; [IO.File]::WriteAllText($file, $text) }
function Invoke-Setup([string] $game, [string[]] $options, [string] $from = $beside) {
    $start = New-Object Diagnostics.ProcessStartInfo "$from\installer.exe", "$options --game `"$game`""
    $start.UseShellExecute = $false; $start.RedirectStandardOutput = $true
    $process = [Diagnostics.Process]::Start($start)
    $text = $process.StandardOutput.ReadToEnd(); $process.WaitForExit()
    [pscustomobject]@{ Ok = $process.ExitCode -eq 0; Text = $text.Trim() }
}
function Get-State([string] $game) { @(Get-ChildItem $game -Recurse -File | Sort-Object FullName | ForEach-Object { $_.FullName.Substring($game.Length) + ' ' + (Get-FileHash $_.FullName).Hash }) }
function Compare-State($first, $second) { @(Compare-Object @($first) @($second) | ForEach-Object { $_.SideIndicator + ' ' + $_.InputObject }) -join '; ' }

try {
    if ($ModKit) { Copy-Item $ModKit $beside }
    else { Invoke-WebRequest 'https://github.com/XLG-WSM/BepInEx/releases/download/em26-modkit-v2.3.0/EM26-ModKit-2.3.0.zip' -OutFile "$beside\EM26-ModKit-2.3.0.zip" -UseBasicParsing }

    if ($Part -eq 1) {
        # A new player, with the real download.
        $game = New-Game; $clean = Get-State $game
        $run = Invoke-Setup $game '--install' $(if ($ModKit) { $beside } else { $alone }) # Without -ModKit, the installer downloads it itself.
        $list = (Get-Content "$game\BepInEx\WSM-ModKit\manifest.json" -Raw | ConvertFrom-Json).Files.PSObject.Properties
        $wrong = @($list | Where-Object { !(Test-Path "$game\$($_.Name)") -or (Get-FileHash "$game\$($_.Name)").Hash -ne $_.Value })
        Check 'new player: installs ModKit and Quality' ($run.Ok -and (Test-Path "$game\BepInEx\plugins\Quality\Quality.dll") -and (Test-Path "$game\BepInEx\plugins\QualityLib\QualityLib.dll")) $run.Text
        Check 'new player: every ModKit file is right' ($wrong.Count -eq 0 -and @($list).Count -gt 200) "$($wrong.Name)"
        $installed = Get-State $game
        $run = Invoke-Setup $game '--install'
        Check 'installing again changes nothing' ($run.Ok -and !(Compare-State $installed (Get-State $game))) (Compare-State $installed (Get-State $game))

        # ModKit makes these on the first start.
        Add-File "$game\BepInEx\interop\Made.dll" 'made'; Add-File "$game\BepInEx\cache\made" 'made'; Add-File "$game\BepInEx\unity-libs\Made.dll" 'made'; Add-File "$game\BepInEx\LogOutput.log" 'log'
        Add-File "$game\BepInEx\config\eskimodev.quality.cfg" 'mine'; Add-File "$game\BepInEx\config\ua.esm26.modkit.branding.cfg" 'loader'
        $run = Invoke-Setup $game '--uninstall', '--remove-modkit', '--delete-options'
        Check 'removing everything leaves the game as it was' ($run.Ok -and !(Compare-State $clean (Get-State $game)) -and !(Test-Path "$game\BepInEx") -and !(Test-Path "$game\dotnet")) ((Compare-State $clean (Get-State $game)) + $run.Text)

        Invoke-Setup $game '--install' | Out-Null; $run = Invoke-Setup $game '--uninstall', '--remove-modkit'
        $left = @(Get-ChildItem $game -Recurse -File | ForEach-Object { $_.Name } | Where-Object { $_ -notin 'EsportsManager.exe', 'data' })
        Check 'removing everything but the options keeps only those' ($run.Ok -and $left.Count -gt 0 -and !($left -notmatch '\.cfg$') -and $run.Text -match 'options are kept' -and $run.Text -notmatch 'BepInEx folder') "$left $($run.Text)"
    }

    if ($Part -eq 2) {
        # An older Quality beside another mod.
        $game = New-Game; Invoke-Setup $game '--install' | Out-Null
        Add-File "$game\BepInEx\plugins\Quality\Quality.dll" 'older'; Add-File "$game\BepInEx\plugins\Quality\gone.dll" 'older'; Add-File "$game\BepInEx\plugins\Quality\notes.txt" 'the player''s own'
        Add-Content "$game\BepInEx\plugins\Quality\installed-files.txt" "BepInEx/plugins/Quality/gone.dll`r`n../outside.txt`r`nBepInEx/plugins/Other/Other.dll"
        Add-File "$work\outside.txt" 'outside'
        Add-File "$game\BepInEx\plugins\Other\Other.dll" 'other mod'; Add-File "$game\BepInEx\config\other.cfg" 'other settings'; Add-File "$game\BepInEx\config\eskimodev.quality.cfg" 'mine'; Add-File "$game\BepInEx\config\BepInEx.cfg" 'loader settings'
        $others = { @(Get-State $game | Where-Object { $_ -match 'Other|other\.cfg|notes\.txt|eskimodev|BepInEx\.cfg' }) }; $before = & $others
        $run = Invoke-Setup $game '--install'
        Check 'update: replaces the old files and takes away the ones no longer used' ($run.Ok -and (Get-Item "$game\BepInEx\plugins\Quality\Quality.dll").Length -gt 100 -and !(Test-Path "$game\BepInEx\plugins\Quality\gone.dll")) $run.Text
        Check 'update: leaves other mods and all settings alone' (!(Compare-State $before (& $others)) -and (Test-Path "$work\outside.txt")) (Compare-State $before (& $others))
        $state = Get-State $game; $run = Invoke-Setup $game '--uninstall', '--remove-modkit'
        Check 'uninstall: won''t remove ModKit while another mod needs it' (!$run.Ok -and $run.Text -match 'Other' -and !(Compare-State $state (Get-State $game))) $run.Text
        $run = Invoke-Setup $game '--uninstall'
        Check 'uninstall: takes only Quality' ($run.Ok -and !(Test-Path "$game\BepInEx\plugins\Quality\Quality.dll") -and !(Test-Path "$game\BepInEx\plugins\QualityLib") -and !(Compare-State $before (& $others)) -and (Test-Path "$game\winhttp.dll")) $run.Text
        $run = Invoke-Setup $game '--uninstall'
        Check 'uninstall: says so if there is nothing to remove' (!$run.Ok -and $run.Text -match "isn't installed") $run.Text
    }

    if ($Part -eq 3) {
        # Another mod that is built on QualityLib.
        $game = New-Game; Invoke-Setup $game '--install' | Out-Null
        Add-File "$game\BepInEx\plugins\Friend\Friend.dll" "code`0QualityLib`0more"
        $run = Invoke-Setup $game '--uninstall'
        Check 'uninstall: keeps QualityLib for a mod that uses it' ($run.Ok -and (Test-Path "$game\BepInEx\plugins\QualityLib\QualityLib.dll") -and !(Test-Path "$game\BepInEx\plugins\Quality\Quality.dll") -and $run.Text -match 'Friend') $run.Text

        # Other loaders and damage.
        $game = New-Game; Add-File "$game\winhttp.dll" 'old loader'; Add-File "$game\BepInEx\core\Old.dll" 'old loader'; Add-File "$game\BepInEx\config\BepInEx.cfg" 'loader settings'
        $state = Get-State $game; $run = Invoke-Setup $game '--install'
        Check 'another loader: asks first' (!$run.Ok -and !(Compare-State $state (Get-State $game))) $run.Text
        $run = Invoke-Setup $game '--install', '--replace-loader'
        Check 'another loader: replaced once agreed, with its settings set aside' ($run.Ok -and (Invoke-Setup $game '--status').Text -match 'Loader: ModKit 2' -and [IO.File]::ReadAllText("$game\BepInEx\config\BepInEx.cfg.old") -eq 'loader settings' -and [IO.File]::ReadAllText("$game\BepInEx\config\BepInEx.cfg") -match '6000.5.10f1.zip') $run.Text
        $own = [IO.File]::ReadAllText("$game\BepInEx\config\BepInEx.cfg") + "`r`n# the player's own"; Add-File "$game\BepInEx\config\BepInEx.cfg" $own
        Remove-Item "$game\winhttp.dll"; $run = Invoke-Setup $game '--install'
        Check 'a missing loader file is repaired, with ModKit''s settings kept' ($run.Ok -and (Test-Path "$game\winhttp.dll") -and $run.Text -match 'Repaired' -and [IO.File]::ReadAllText("$game\BepInEx\config\BepInEx.cfg") -eq $own) $run.Text

        # The iamgri mod, made up of empty files with its names.
        $game = New-Game; $mod = "$game\BepInEx\plugins\IamgriBetter\IamgriBetter.dll"; Add-File $mod ''; Add-File "$game\BepInEx\plugins\IamgriBetter\data\words.txt" ''
        $theirs = { @(Get-State $game | Where-Object { $_ -match 'IamgriBetter' }) }; $before = & $theirs
        $state = Get-State $game; $run = Invoke-Setup $game '--install'
        Check 'iamgri mod: asks first and changes nothing' (!$run.Ok -and $run.Text -match '--beside-iamgri' -and !(Compare-State $state (Get-State $game))) $run.Text
        Check 'iamgri mod: the status says it is there' ((Invoke-Setup $game '--status').Text -match 'iamgri mod: found')
        $lock = [IO.File]::Open($mod, 'Open', 'Read', 'None') # Now the installer fails if it opens the file.
        try {
            $run = Invoke-Setup $game '--install', '--beside-iamgri'
            Check 'iamgri mod: installs beside it once agreed' ($run.Ok -and (Test-Path "$game\BepInEx\plugins\Quality\Quality.dll")) $run.Text
            $run = Invoke-Setup $game '--uninstall'
            Check 'iamgri mod: uninstalling doesn''t ask' ($run.Ok -and !(Test-Path "$game\BepInEx\plugins\Quality\Quality.dll") -and !(Test-Path "$game\BepInEx\plugins\QualityLib")) $run.Text
        }
        finally { $lock.Dispose() }
        Check 'iamgri mod: its files are the same before and after' (!(Compare-State $before (& $theirs))) (Compare-State $before (& $theirs))

        $game = New-Game; Add-File "$game\BepInEx-other-mods\plugins\IamgriBetter\IamgriBetter.dll" ''
        $run = Invoke-Setup $game '--install'
        Check 'iamgri mod: a second set beside BepInEx doesn''t count' ($run.Ok -and (Invoke-Setup $game '--status').Text -notmatch 'iamgri') $run.Text
        Add-File "$game\BepInEx\plugins\Mine\deep\IAMGRI.dll" ''; $state = Get-State $game; $run = Invoke-Setup $game '--install'
        Check 'iamgri mod: a DLL alone counts, at any depth and also for an update' (!$run.Ok -and $run.Text -match '--beside-iamgri' -and !(Compare-State $state (Get-State $game))) $run.Text
    }

    if ($Part -eq 4) {
        # Things in the way.
        $game = New-Game; Copy-Item "$env:SystemRoot\System32\PING.EXE" "$game\EsportsManager.exe" -Force
        $state = Get-State $game; $open = Start-Process "$game\EsportsManager.exe" '-n 60 127.0.0.1' -WindowStyle Hidden -PassThru
        try {
            Start-Sleep -Milliseconds 500
            $run = Invoke-Setup $game '--install'
            Check 'refuses while the game is open' (!$run.Ok -and $run.Text -match 'is open' -and !(Compare-State $state (Get-State $game))) $run.Text
            $second = New-Game
            Check 'another copy of the game may be open' ((Invoke-Setup $second '--install').Ok)
        }
        finally { $open.Kill() }

        $game = New-Game; Invoke-Setup $game '--install' | Out-Null
        Add-File "$game\BepInEx\plugins\Quality\Quality.dll" 'older'; Add-File "$game\BepInEx\plugins\QualityLib\QualityLib.dll" 'older'
        $state = Get-State $game; $lock = [IO.File]::Open("$game\BepInEx\plugins\QualityLib\QualityLib.dll", 'Open', 'Read', 'Read')
        try { $run = Invoke-Setup $game '--install' } finally { $lock.Dispose() }
        Check 'a failure halfway puts everything back' (!$run.Ok -and $run.Text -match 'as it was before' -and !(Compare-State $state (Get-State $game))) ($run.Text + (Compare-State $state (Get-State $game)))

        Add-File "$game\vortex.deployment.json" '{"files":[{"relPath":"BepInEx\\plugins\\Quality\\Quality.dll"}]}'
        $run = Invoke-Setup $game '--install'
        Check 'leaves a Quality from Vortex to Vortex' (!$run.Ok -and $run.Text -match 'Vortex') $run.Text

        $run = Invoke-Setup $work '--install'
        Check 'refuses a folder without the game' (!$run.Ok -and $run.Text -match "isn't the game") $run.Text
    }
}
finally { Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue }
exit [int]($script:failed -gt 0)
