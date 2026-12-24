# Invoked from build.ps1 with the repository root as the working directory.
param([string]$Compiler, [string[]]$Flags)
$ErrorActionPreference = 'Stop'
$root = "build\update test $([Guid]::NewGuid().ToString('N').Substring(0,8))"
New-Item -ItemType Directory -Path "$root\success","$root\rollback" | Out-Null
$worker = "$root\test-worker.exe"
Invoke-FileshrdStep $Compiler ($Flags + @('/t:winexe',"/out:$worker",'/define:TEST_WORKER',
    '/r:System.Windows.Forms.dll','updater\Swap.cs'))
$source = @('src\Runner.cs','src\Tools.cs','src\Releases.cs','tests\UpdateFixture.cs')
foreach ($mode in 'success','rollback') {
    $dir = "$root\$mode"
    $app = "$dir\fileshrd.exe"
    $helper = if ($mode -eq 'success') { 'build\Swap.exe' } else { $worker }
    Invoke-FileshrdStep $Compiler ($Flags + @('/t:exe',"/out:$app","/resource:$helper,Swap.exe") + $source)
    if ($mode -eq 'success') { Invoke-FileshrdStep $app @('validate') }
    $before = (Get-FileHash -LiteralPath $app).Hash
    $defines = if ($mode -eq 'success') { 'NEW' } else { 'NEW;BROKEN' }
    Invoke-FileshrdStep $Compiler ($Flags + @('/t:exe',"/out:$root\fileshrd.exe","/define:$defines") + $source)
    Copy-Item -LiteralPath "$root\fileshrd.exe" -Destination "$dir\incoming.exe"
    $expected = if ($mode -eq 'success') { (Get-FileHash -LiteralPath "$dir\incoming.exe").Hash } else { $before }
    $marker = if ($mode -eq 'success') { "$dir\opened" } else { "$dir\restored" }
    Invoke-FileshrdStep $app @('swap')
    $deadline = [DateTime]::UtcNow.AddSeconds(15)
    while (!(Test-Path -LiteralPath $marker) -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Milliseconds 100 }
    if (!(Test-Path -LiteralPath $marker) -or (Get-FileHash -LiteralPath $app).Hash -ne $expected) {
        Get-ChildItem -LiteralPath $dir -Filter test-status -Recurse | ForEach-Object { Get-Content -LiteralPath $_.FullName }
        throw "Update test failed ($mode)"
    }
    Write-Output "Passed update $mode, running version $(Get-Content -LiteralPath $marker)"
}
