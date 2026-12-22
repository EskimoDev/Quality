# Check the result reader without building or starting a game.
$ErrorActionPreference = 'Stop'
$script = Join-Path $PSScriptRoot 'run-tests.ps1'
$errors = $null
$tree = [Management.Automation.Language.Parser]::ParseFile($script, [ref]$null, [ref]$errors)
if ($errors) { throw ($errors -join [Environment]::NewLine) }
$reader = $tree.Find({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Assert-TestResults' }, $true)
. ([scriptblock]::Create($reader.Extent.Text))

$list = '> tests', '  menu: open', '  menu, open', '  other', '= ok, 0.0s', '> test shared folder menu', '  extra output'
$pass = 'PASS menu: open, 0.0s'
$skip = 'SKIP menu, open, 0,1s: unavailable'
$commands = 'test MENU', 'test menu:  open'
Assert-TestResults ($list + $pass + $list + $skip) $commands
Assert-TestResults ($list + $pass + $skip + 'FAIL other, 1.0s: wrong') @('test')

function Assert-Problem($Lines, $Expected) {
    try { Assert-TestResults $Lines $commands }
    catch { if ($_.Exception.Message.Contains($Expected)) { return }; throw }
    throw "Did not report $Expected"
}
Assert-Problem ($list + $pass) "'menu, open', got 0"
Assert-Problem ($list + $pass + $skip + $pass) "'menu: open', got 2"
