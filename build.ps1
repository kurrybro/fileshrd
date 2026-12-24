[CmdletBinding()]
param(
    [switch] $Test,
    [switch] $Media,
    [switch] $Live,
    [string] $ToolHome
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The 64-bit .NET Framework compiler is missing.' }
$flags = @('/nologo','/platform:x64','/optimize+','/codepage:65001','/warnaserror+')
foreach ($assembly in 'System.Web','System.Web.Extensions','System.IO.Compression','System.IO.Compression.FileSystem','System.Xaml') {
    $flags += "/r:$assembly.dll"
}
foreach ($assembly in 'PresentationCore','PresentationFramework','WindowsBase') {
    $flags += "/r:$framework\WPF\$assembly.dll"
}
$resources = @('/win32manifest:src\App.manifest','/win32icon:src\wave.ico',
    '/resource:src\Main.xaml,Main.xaml','/resource:LICENSE,LICENSE','/resource:CREDITS.txt,CREDITS.txt')

function Invoke-WavekeepStep {
    param([string] $FilePath, [string[]] $Arguments)
    & $FilePath @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$FilePath exited with code $LASTEXITCODE" }
}

Push-Location -LiteralPath $PSScriptRoot
try {
    New-Item -ItemType Directory -Force -Path build,dist | Out-Null
    $sources = @(Get-ChildItem -LiteralPath src -Filter '*.cs' -File | Sort-Object Name | ForEach-Object { $_.FullName })
    Invoke-WavekeepStep $compiler ($flags + $resources + @('/t:winexe','/out:dist\Wavekeep.exe','/main:Wavekeep.Program') + $sources)
    Copy-Item -LiteralPath LICENSE,CREDITS.txt -Destination dist -Force
    $checksum = (Get-FileHash -LiteralPath dist\Wavekeep.exe -Algorithm SHA256).Hash.ToLowerInvariant()
    "$checksum  Wavekeep.exe" | Set-Content -LiteralPath dist\SHA256SUMS -Encoding ascii
    Write-Output "Built dist\Wavekeep.exe ($checksum)"

    if ($Test -or $Media -or $Live) {
        $checks = @('/t:exe','/out:build\InterfaceTests.exe','/main:Wavekeep.InterfaceTests','tests\InterfaceTests.cs')
        Invoke-WavekeepStep $compiler ($flags + $resources + $checks + $sources)
        $checks = @('/t:exe','/out:build\EngineTests.exe','/main:Wavekeep.EngineTests','tests\EngineTests.cs')
        Invoke-WavekeepStep $compiler ($flags + $checks + $sources)
        $checks = @('/t:exe','/out:build\Setup.exe','/main:Wavekeep.Setup','tests\Setup.cs')
        Invoke-WavekeepStep $compiler ($flags + $checks + $sources)
        if (!$ToolHome) { $ToolHome = Join-Path $PSScriptRoot 'build\test-home' }
        $ToolHome = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ToolHome)
        Push-Location -LiteralPath build
        try {
            Invoke-WavekeepStep '.\EngineTests.exe' @('unit')
            Invoke-WavekeepStep '.\InterfaceTests.exe' @()
            if ($Media -or $Live) {
                Invoke-WavekeepStep '.\Setup.exe' @($ToolHome)
                $fixtures = Join-Path 'fixtures' ([guid]::NewGuid().ToString('N'))
                Invoke-WavekeepStep '.\EngineTests.exe' @($fixtures,(Join-Path $ToolHome 'tools-2'))
            }
            if ($Live) { Invoke-WavekeepStep '.\InterfaceTests.exe' @($ToolHome) }
        } finally { Pop-Location }
    }
} finally { Pop-Location }
