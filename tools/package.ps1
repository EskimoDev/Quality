# Makes the two downloads from a tested build: the plain mod file (Nexus, Vortex, by hand) and the installer.
# Example: tools\package.ps1 -Label beta                                        takes what was built in this checkout
#          tools\package.ps1 -Label beta -Plugins "<game folder>\BepInEx\plugins"  takes the files from a game folder
param(
    [string] $Checkout = '',                     # Another checkout to take the built files from.
    [string] $Plugins = '',                      # Or a plugins folder with Quality and QualityLib in it.
    [string] $Label = '',                        # For example "beta". Only changes the file names.
    [string] $Out                                # The dist folder of this repository if you leave it out.
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..").Path
if (!$Out) { $Out = "$root\dist" }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

if (!$Checkout) { $Checkout = $root }
$from = @{}
foreach ($folder in 'Quality', 'QualityLib') { $from[$folder] = (Resolve-Path $(if ($Plugins) { "$Plugins\$folder" } else { "$Checkout\src\$folder\bin\Release\net6.0" })).Path }

$version = (Get-Item "$($from.Quality)\Quality.dll").VersionInfo.ProductVersion.Split('+')[0]
$library = (Get-Item "$($from.QualityLib)\QualityLib.dll").VersionInfo.ProductVersion.Split('+')[0]
if ($version -ne $library) { throw "Quality is $version, but QualityLib is $library. Package the two that were built together." }
# The game shows the version written in the code. It has to be the one of the file.
foreach ($folder in 'Quality', 'QualityLib') {
    $code = [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes("$($from[$folder])\$folder.dll"))
    $shown = [regex]::Match($code, "eskimodev\.$($folder.ToLower())[\x01-\x20]$folder[\x01-\x20]([0-9][0-9A-Za-z.-]*?)\x00").Groups[1].Value
    if ($shown -ne $version) { throw "$folder.dll is $version, but tells the game it is '$shown'. Both come from src\Directory.Build.props, so build all of it again." }
}
$name = if ($Label) { "$version-$Label" } else { $version }

# Everything in the two folders, so translations come along. The licence is always the one from this repository.
$files = [ordered]@{}
foreach ($folder in 'Quality', 'QualityLib') {
    $base = $from[$folder]
    Get-ChildItem $base -Recurse -File | Where-Object { $_.Extension -in '.dll', '.xml', '.po' } | Sort-Object FullName |
        ForEach-Object { $files["BepInEx/plugins/$folder/" + $_.FullName.Substring($base.Length + 1).Replace('\', '/')] = $_.FullName }
}
$files['BepInEx/plugins/Quality/LICENSE.txt'] = "$root\LICENSE"

New-Item -ItemType Directory -Force $Out | Out-Null
$zip = Join-Path (Resolve-Path $Out).Path "Quality-$name.zip"
if (Test-Path $zip) { Remove-Item $zip }
$archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    foreach ($file in $files.GetEnumerator()) {
        $entry = $archive.CreateEntry($file.Key, 'Optimal')
        $entry.LastWriteTime = [DateTimeOffset]'2026-01-01T00:00:00Z' # The same files always give the same zip.
        $stream = $entry.Open()
        try { $bytes = [IO.File]::ReadAllBytes($file.Value); $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
    }
}
finally { $archive.Dispose() }

dotnet build "$root\installer" -c Release -nologo -v quiet "-p:Package=$zip" "-p:Version=$version"
if ($LASTEXITCODE) { throw 'The installer did not build.' }
$installer = Join-Path $Out "Quality-Installer-$name.exe"
Copy-Item "$root\installer\bin\Release\net472\Quality-Installer.exe" $installer -Force

Get-Item $zip, $installer | ForEach-Object { [pscustomobject]@{ File = $_.Name; KB = [math]::Round($_.Length / 1KB); SHA256 = (Get-FileHash $_.FullName).Hash.ToLower() } } | Format-List
$files.Keys
