# Tests the installer on made-up game folders in the temporary folder. It needs no game, and never looks at the real one.
# Example: tools\test-installer.ps1 -Installer dist\Quality-Installer-0.13.0.exe
# Downloads EM26 ModKit from its author's release page, unless -ModKit names the zip. The same goes for plain BepInEx and -BepInEx.
# The six parts don't depend on each other, so they run at the same time. -Part runs one of them.
param([Parameter(Mandatory)] [string] $Installer, [string] $ModKit, [string] $BepInEx, [ValidateRange(0, 6)] [int] $Part = 0)
$ErrorActionPreference = 'Stop'
if (!$Part) {
    $options = '-NoProfile -ExecutionPolicy Bypass -File "{0}" -Installer "{1}"' -f $PSCommandPath, (Resolve-Path $Installer).Path
    if ($ModKit) { $options += ' -ModKit "{0}"' -f (Resolve-Path $ModKit).Path }
    if ($BepInEx) { $options += ' -BepInEx "{0}"' -f (Resolve-Path $BepInEx).Path }
    $runs = 1..6 | ForEach-Object {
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
function Get-Loader([string] $game) { @(Get-State $game | Where-Object { $_ -notmatch '^\\(EsportsManager|Quality-loader-backup|BepInEx\\(plugins|patchers|config)\\)' }) } # Only the loader's own files.
function Get-Zip([string] $file) {
    $zip = [IO.Compression.ZipFile]::OpenRead($file); $sha = [Security.Cryptography.SHA256]::Create()
    try {
        foreach ($entry in $zip.Entries | Where-Object { $_.Name }) {
            $stream = $entry.Open()
            try { '\' + $entry.FullName.Replace('/', '\') + ' ' + [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') } finally { $stream.Dispose() }
        }
    }
    finally { $zip.Dispose() }
}

try {
    if ($ModKit) { Copy-Item $ModKit $beside }
    else { Invoke-WebRequest 'https://github.com/XLG-WSM/BepInEx/releases/download/em26-modkit-v2.3.0/EM26-ModKit-2.3.0.zip' -OutFile "$beside\EM26-ModKit-2.3.0.zip" -UseBasicParsing }
    if ($Part -ge 5) {
        $plainName = 'BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794+54792c7.zip'
        if ($BepInEx) { Copy-Item $BepInEx "$beside\$plainName" }
        else { Invoke-WebRequest 'https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794%2B54792c7.zip' -OutFile "$beside\$plainName" -UseBasicParsing }
        $plain = @(Get-Zip "$beside\$plainName")
    }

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
        Set-ItemProperty "$game\BepInEx\plugins\Quality\Quality.dll" IsReadOnly $true
        $state = Get-State $game; $lock = [IO.File]::Open("$game\BepInEx\plugins\QualityLib\QualityLib.dll", 'Open', 'Read', 'Read')
        try { $run = Invoke-Setup $game '--install' } finally { $lock.Dispose() }
        Check 'a failure halfway puts everything back' (!$run.Ok -and $run.Text -match 'as it was before' -and !(Compare-State $state (Get-State $game)) -and (Get-Item "$game\BepInEx\plugins\Quality\Quality.dll").IsReadOnly) ($run.Text + (Compare-State $state (Get-State $game)))

        # The same with a file in a folder that takes no new files: the installer can take it away, but not put it back.
        $folder = "$game\BepInEx\plugins\Quality\old"; Add-File "$folder\gone.dll" 'the only copy'
        Add-Content "$game\BepInEx\plugins\Quality\installed-files.txt" 'BepInEx/plugins/Quality/old/gone.dll'
        icacls $folder /deny "*$([Security.Principal.WindowsIdentity]::GetCurrent().User.Value):(WD)" | Out-Null
        $state = Get-State $game; $lock = [IO.File]::Open("$game\BepInEx\plugins\QualityLib\QualityLib.dll", 'Open', 'Read', 'Read')
        try { $run = Invoke-Setup $game '--install' } finally { $lock.Dispose() }
        $kept = if ($run.Text -match 'Quality-installer-[0-9a-f]{32}') { Join-Path ([IO.Path]::GetTempPath()) $Matches[0] }
        Check 'a file that can''t be put back is named and kept' (!$run.Ok -and $run.Text -match 'couldn''t be put back: [^,]*\\old\\gone\.dll\. ' -and $kept -and @(Get-ChildItem $kept -File -ErrorAction SilentlyContinue | Where-Object { [IO.File]::ReadAllText($_.FullName) -eq 'the only copy' }).Count -eq 1) $run.Text
        Check 'a file that can''t be put back doesn''t stop the others' ((Compare-State $state (Get-State $game)) -match '^<= \\BepInEx\\plugins\\Quality\\old\\gone\.dll \w+$') (Compare-State $state (Get-State $game))
        if ($kept) { Remove-Item $kept -Recurse -Force -ErrorAction SilentlyContinue }

        Add-File "$game\vortex.deployment.json" '{"files":[{"relPath":"BepInEx\\plugins\\Quality\\Quality.dll"}]}'
        $run = Invoke-Setup $game '--install'
        Check 'leaves a Quality from Vortex to Vortex' (!$run.Ok -and $run.Text -match 'Vortex') $run.Text

        $game = New-Game; Invoke-Setup $game '--install' | Out-Null
        Add-File "$game\vortex.deployment.json" '{"files":[{"relPath":"BepInEx\\core\\BepInEx.Core.dll"}]}'; Add-File "$game\BepInEx\plugins\Quality\Quality.dll" 'older'
        $run = Invoke-Setup $game '--install'
        Check 'a loader from Vortex: Quality is installed next to it' ($run.Ok -and $run.Text -match 'already there' -and (Get-Item "$game\BepInEx\plugins\Quality\Quality.dll").Length -gt 100) $run.Text
        $state = Get-State $game; $run = Invoke-Setup $game '--install', '--loader', 'bepinex', '--replace-loader'
        Check 'a loader from Vortex: isn''t switched' (!$run.Ok -and $run.Text -match 'Vortex' -and !(Compare-State $state (Get-State $game))) $run.Text
        $run = Invoke-Setup $game '--uninstall', '--remove-loader'
        Check 'a loader from Vortex: isn''t removed' (!$run.Ok -and $run.Text -match 'Vortex' -and !(Compare-State $state (Get-State $game))) $run.Text
        Remove-Item "$game\winhttp.dll"; $state = Get-State $game; $run = Invoke-Setup $game '--install'
        Check 'a loader from Vortex: isn''t repaired' (!$run.Ok -and $run.Text -match 'Vortex' -and !(Compare-State $state (Get-State $game))) $run.Text

        $run = Invoke-Setup $work '--install'
        Check 'refuses a folder without the game' (!$run.Ok -and $run.Text -match "isn't the game") $run.Text
    }

    if ($Part -eq 5) {
        # Plain BepInEx for a new player.
        $list = @(Get-Content "$PSScriptRoot\..\installer\bepinex-files.txt" | ForEach-Object { $hash, $name = $_ -split ' ', 2; '\' + $name.Replace('/', '\') + ' ' + $hash.ToUpper() })
        Check 'BepInEx: the installer''s list is the one of the zip' ($list.Count -eq 229 -and !(Compare-State $plain $list)) (Compare-State $plain $list)
        $game = New-Game; $clean = Get-State $game
        $run = Invoke-Setup $game '--install', '--loader', 'bepinex' $(if ($BepInEx) { $beside } else { $alone }) # Without -BepInEx, the installer downloads it itself.
        Check 'BepInEx: installs it with Quality, and every file is right' ($run.Ok -and (Test-Path "$game\BepInEx\plugins\Quality\Quality.dll") -and !(Test-Path "$game\BepInEx\config\BepInEx.cfg") -and !(Compare-State $plain (Get-Loader $game))) ($run.Text + (Compare-State $plain (Get-Loader $game)))
        $run = Invoke-Setup $game '--status'
        Check 'BepInEx: the status names it' ($run.Text -match 'Loader: BepInEx 6\.0\.0-be\.794(\r|\n|$)') $run.Text

        Add-File "$game\BepInEx\config\BepInEx.cfg" 'UnityBaseLibrariesSource = https://example.org/{VERSION}.zip'
        Add-File "$game\BepInEx\plugins\Quality\Quality.dll" 'older'; $run = Invoke-Setup $game '--install'
        Check 'BepInEx: an update of Quality keeps it' ($run.Ok -and $run.Text -match 'already there' -and (Get-Item "$game\BepInEx\plugins\Quality\Quality.dll").Length -gt 100 -and !(Compare-State $plain (Get-Loader $game))) $run.Text
        $state = Get-State $game; Remove-Item "$game\winhttp.dll", "$game\BepInEx\core\BepInEx.Unity.IL2CPP.dll"
        Check 'BepInEx: the status says that files are missing' ((Invoke-Setup $game '--status').Text -match 'Loader: BepInEx .*files missing')
        $run = Invoke-Setup $game '--install'
        Check 'BepInEx: missing files are repaired, with its settings kept' ($run.Ok -and $run.Text -match 'Repaired' -and !(Compare-State $state (Get-State $game))) ($run.Text + (Compare-State $state (Get-State $game)))

        Add-File "$game\BepInEx\plugins\Other\Other.dll" 'other mod'; $state = Get-State $game
        $run = Invoke-Setup $game '--uninstall', '--remove-loader'
        Check 'BepInEx: isn''t removed while another mod needs it' (!$run.Ok -and $run.Text -match 'Other' -and !(Compare-State $state (Get-State $game))) $run.Text
        Remove-Item "$game\BepInEx\plugins\Other" -Recurse
        Add-File "$game\BepInEx\interop\Made.dll" 'made'; Add-File "$game\BepInEx\cache\made" 'made'; Add-File "$game\BepInEx\unity-libs\Made.dll" 'made'; Add-File "$game\BepInEx\LogOutput.log" 'log'
        $run = Invoke-Setup $game '--uninstall', '--remove-loader', '--delete-options'
        Check 'BepInEx: removing everything leaves the game as it was' ($run.Ok -and !(Compare-State $clean (Get-State $game)) -and !(Test-Path "$game\BepInEx") -and !(Test-Path "$game\dotnet")) ((Compare-State $clean (Get-State $game)) + $run.Text)

        # A damaged zip. The proxy that isn't there keeps the installer from downloading a good one.
        $damaged = "$work\damaged"; New-Item -ItemType Directory $damaged | Out-Null; Copy-Item $Installer "$damaged\installer.exe"
        $bytes = [IO.File]::ReadAllBytes("$beside\$plainName"); $bytes[1000000] = $bytes[1000000] -bxor 1; [IO.File]::WriteAllBytes("$damaged\$plainName", $bytes)
        Add-File "$damaged\installer.exe.config" '<configuration><system.net><defaultProxy><proxy proxyaddress="http://127.0.0.1:9" bypassonlocal="false" /></defaultProxy></system.net></configuration>'
        $game = New-Game; $run = Invoke-Setup $game '--install', '--loader', 'bepinex' $damaged
        Check 'BepInEx: a damaged zip is refused' (!$run.Ok -and $run.Text -match 'BepInEx couldn''t be downloaded' -and $run.Text.Contains($plainName) -and !(Compare-State $clean (Get-State $game))) $run.Text
        Check 'no download: the message has the address of BepInEx' ($run.Text.Contains('https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794%2B54792c7.zip')) $run.Text
        $run = Invoke-Setup $game '--install' $damaged
        Check 'no download: the message has the address of ModKit' (!$run.Ok -and $run.Text.Contains('https://github.com/XLG-WSM/BepInEx/releases/download/em26-modkit-v2.3.0/EM26-ModKit-2.3.0.zip')) $run.Text

        # Settings of a ModKit that is gone.
        $game = New-Game; Invoke-Setup $game '--install' | Out-Null; Invoke-Setup $game '--uninstall', '--remove-modkit' | Out-Null
        $run = Invoke-Setup $game '--install', '--loader', 'bepinex'
        Check 'BepInEx: doesn''t get the settings ModKit left' ($run.Ok -and !(Test-Path "$game\BepInEx\config\BepInEx.cfg") -and [IO.File]::ReadAllText("$game\BepInEx\config\BepInEx.cfg.old") -match '6000.5.10f1.zip') $run.Text

        # Other builds, made up of a DLL with their version.
        foreach ($build in 700, 1000) { Add-Type "[assembly: System.Reflection.AssemblyInformationalVersion(`"6.0.0-be.$build+test`")] public class Build$build { }" -OutputAssembly "$work\build$build.dll" }
        $game = New-Game; Add-File "$game\winhttp.dll" 'loader'; Add-File "$game\BepInEx\core\BepInEx.Unity.IL2CPP.dll" ''
        Copy-Item "$work\build700.dll" "$game\BepInEx\core\BepInEx.Unity.IL2CPP.dll"; $state = Get-State $game
        $run = Invoke-Setup $game '--install'
        Check 'an older BepInEx: asks first' (!$run.Ok -and $run.Text -match 'another mod loader' -and !(Compare-State $state (Get-State $game))) $run.Text
        Copy-Item "$work\build1000.dll" "$game\BepInEx\core\BepInEx.Unity.IL2CPP.dll"; $state = Get-Loader $game
        $run = Invoke-Setup $game '--install'
        Check 'a newer BepInEx: accepted and left alone' ($run.Ok -and $run.Text -match 'be\.1000 was already there' -and !(Compare-State $state (Get-Loader $game))) $run.Text
        $state = Get-State $game; $run = Invoke-Setup $game '--install', '--loader', 'modkit', '--replace-loader'
        Check 'a newer BepInEx: isn''t switched, because its files aren''t known' (!$run.Ok -and $run.Text -match 'by hand' -and !(Compare-State $state (Get-State $game))) $run.Text
    }

    if ($Part -eq 6) {
        # From ModKit to plain BepInEx and back, with another mod and everything a first start makes.
        $game = New-Game; Invoke-Setup $game '--install' | Out-Null; $before = Get-Loader $game
        Add-File "$game\BepInEx\plugins\Other\Other.dll" 'other mod'; Add-File "$game\BepInEx\patchers\Early.dll" 'other patcher'; Add-File "$game\BepInEx\config\other.cfg" 'other settings'; Add-File "$game\BepInEx\config\eskimodev.quality.cfg" 'mine'
        $settings = "$game\BepInEx\config\BepInEx.cfg"; $own = [IO.File]::ReadAllText($settings) + "`r`n# the player's own"; Add-File $settings $own
        $made = { foreach ($file in 'interop\Made.dll', 'cache\made', 'unity-libs\Made.dll', 'WSM-ModKit-Detailed.log') { Add-File "$game\BepInEx\$file" 'made' } }; & $made
        $mods = { @(Get-State $game | Where-Object { $_ -match '^\\BepInEx\\(plugins|patchers|config)\\' -and $_ -notmatch 'ModKit\.Branding\.dll|\\BepInEx\.cfg ' }) }; $kept = & $mods
        $backups = { @(Get-ChildItem $game -Directory -Filter 'Quality-loader-backup-*' | Sort-Object Name | ForEach-Object { $_.FullName }) }

        $state = Get-State $game; $run = Invoke-Setup $game '--install', '--loader', 'bepinex'
        Check 'switch: only when asked' (!$run.Ok -and $run.Text -match '--replace-loader' -and !(Compare-State $state (Get-State $game))) $run.Text

        $library = "$game\BepInEx\plugins\QualityLib\QualityLib.dll"; $good = [IO.File]::ReadAllBytes($library); Add-File $library 'older'
        $state = Get-State $game; $lock = [IO.File]::Open($library, 'Open', 'Read', 'Read')
        try { $run = Invoke-Setup $game '--install', '--loader', 'bepinex', '--replace-loader' } finally { $lock.Dispose() }
        Check 'switch: a failure halfway puts everything back' (!$run.Ok -and $run.Text -match 'as it was before' -and !(Compare-State $state (Get-State $game)) -and !(& $backups)) ($run.Text + (Compare-State $state (Get-State $game)))
        [IO.File]::WriteAllBytes($library, $good)

        $run = Invoke-Setup $game '--install', '--loader', 'bepinex', '--replace-loader'; $backup = @(& $backups)[0]
        Check 'switch to BepInEx: its files are right and nothing of ModKit is left' ($run.Ok -and !(Compare-State $plain (Get-Loader $game)) -and !(Get-ChildItem $game -Recurse -Filter 'EM2026.ModKit.Branding.dll' | Where-Object { $_.FullName -notmatch 'Quality-loader-backup' }) -and !(Test-Path "$game\BepInEx\WSM-ModKit")) ($run.Text + (Compare-State $plain (Get-Loader $game)))
        Check 'switch to BepInEx: ModKit''s settings are gone' (!(Test-Path $settings) -and !(Test-Path "$settings.old"))
        Check 'switch to BepInEx: other mods and settings are the same' (!(Compare-State $kept (& $mods))) (Compare-State $kept (& $mods))
        Check 'switch to BepInEx: the backup has all of ModKit' ($backup -and $run.Text.Contains((Split-Path $backup -Leaf)) -and [IO.File]::ReadAllText("$backup\BepInEx\config\BepInEx.cfg") -eq $own -and (Compare-State $before (Get-Loader $backup)) -notmatch '<=') $run.Text

        & $made; $own = 'UnityBaseLibrariesSource = https://example.org/{VERSION}.zip'; Add-File $settings $own
        $run = Invoke-Setup $game '--install', '--loader', 'modkit', '--replace-loader'; $backup = @(& $backups)[1]
        Check 'switch to ModKit: its files are right and nothing of BepInEx is left' ($run.Ok -and (Invoke-Setup $game '--status').Text -match 'Loader: ModKit 2' -and !(Compare-State $before (Get-Loader $game))) ($run.Text + (Compare-State $before (Get-Loader $game)))
        Check 'switch to ModKit: it has its own settings' ([IO.File]::ReadAllText($settings) -match 'UnityBaseLibrariesSource\s*=\s*6000\.5\.10f1\.zip' -and !(Test-Path "$settings.old"))
        Check 'switch to ModKit: other mods and settings are the same' (!(Compare-State $kept (& $mods))) (Compare-State $kept (& $mods))
        Check 'switch to ModKit: the backup has all of BepInEx' ($backup -and [IO.File]::ReadAllText("$backup\BepInEx\config\BepInEx.cfg") -eq $own -and (Compare-State $plain (Get-Loader $backup)) -notmatch '<=') $run.Text

        # Files of ModKit the player changed.
        $game = New-Game; Invoke-Setup $game '--install' | Out-Null
        Add-File "$game\doorstop_config.ini" 'mine'; Add-File "$game\BepInEx\core\BepInEx.Unity.IL2CPP.dll" 'mine'
        $state = Get-Loader $game; $run = Invoke-Setup $game '--install'
        Check 'changed files: ModKit stays as it is' ($run.Ok -and $run.Text -match 'already there' -and (Invoke-Setup $game '--status').Text -notmatch 'mixed' -and !(Compare-State $state (Get-Loader $game))) $run.Text
        $run = Invoke-Setup $game '--install', '--loader', 'bepinex', '--replace-loader'; $backup = @(& $backups)[0]
        Check 'changed files: a switch keeps doorstop_config.ini in the backup' ($run.Ok -and $backup -and (Test-Path "$backup\doorstop_config.ini") -and [IO.File]::ReadAllText("$backup\doorstop_config.ini") -eq 'mine' -and !(Compare-State $plain (Get-Loader $game))) ($run.Text + (Compare-State $plain (Get-Loader $game)))

        # Plain BepInEx put over ModKit by hand.
        foreach ($wanted in 'modkit', 'bepinex') {
            $game = New-Game; Invoke-Setup $game '--install' | Out-Null
            Expand-Archive -LiteralPath "$beside\$plainName" -DestinationPath $game -Force
            $state = Get-State $game; $run = Invoke-Setup $game '--status'
            Check "mixture, to ${wanted}: the status says so" ($run.Text -match 'Loader: ModKit .*mixed') $run.Text
            $run = Invoke-Setup $game '--install', '--loader', $wanted
            Check "mixture, to ${wanted}: asks first" (!$run.Ok -and $run.Text -match 'mixture' -and $run.Text -match '--replace-loader' -and !(Compare-State $state (Get-State $game))) $run.Text
            $run = Invoke-Setup $game '--install', '--loader', $wanted, '--replace-loader'; $backup = @(& $backups)[0]
            $right = if ($wanted -eq 'modkit') { $before } else { $plain }
            Check "mixture, to ${wanted}: its files are right and nothing else is left" ($run.Ok -and !(Compare-State $right (Get-Loader $game)) -and (Invoke-Setup $game '--status').Text -notmatch 'mixed') ($run.Text + (Compare-State $right (Get-Loader $game)))
            Check "mixture, to ${wanted}: the backup has the old loader" ($backup -and (Test-Path "$backup\BepInEx\core\BepInEx.Core.dll") -and (Test-Path "$backup\BepInEx\WSM-ModKit\manifest.json")) $run.Text
        }
    }
}
finally { Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue }
exit [int]($script:failed -gt 0)
