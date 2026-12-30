[CmdletBinding()]
param(
    [switch] $Test,
    [switch] $Media,
    [switch] $Live,
    [string] $ToolHome,
    [string] $Version
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The 64-bit .NET Framework compiler is missing.' }
$flags = @('/nologo','/platform:x64','/optimize+','/codepage:65001','/warnaserror+')
foreach ($assembly in 'System.Web','System.Web.Extensions','System.IO.Compression','System.IO.Compression.FileSystem','System.Xaml','System.Windows.Forms','System.Drawing') {
    $flags += "/r:$assembly.dll"
}
foreach ($assembly in 'PresentationCore','PresentationFramework','WindowsBase') {
    $flags += "/r:$framework\WPF\$assembly.dll"
}
$resources = @('/win32manifest:build\App.manifest','/win32icon:src\wave.ico',
    '/resource:src\Main.xaml,Main.xaml','/resource:LICENSE,LICENSE','/resource:CREDITS.txt,CREDITS.txt','/resource:build\Swap.exe,Swap.exe')

function Invoke-FileshrdStep {
    param([string] $FilePath, [string[]] $Arguments)
    & $FilePath @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$FilePath exited with code $LASTEXITCODE" }
}

Push-Location -LiteralPath $PSScriptRoot
try {
    New-Item -ItemType Directory -Force -Path build,dist | Out-Null
    if (!$Version) { $Version = (Get-Content -LiteralPath VERSION -Raw).Trim() }
    if ($Version -cnotmatch '^(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\z') {
        throw 'Enter a three-part version like 2.1.0'
    }
    foreach ($component in $Version.Split('.')) {
        if ([int]$component -gt 65534) { throw 'Version components cannot exceed 65534' }
    }
    "[assembly:System.Reflection.AssemblyVersion(""$Version.0"")]" | Set-Content build\Version.cs -Encoding ascii
    $manifest = Get-Content -Raw -LiteralPath src\App.manifest
    $manifest.Replace('assemblyIdentity version="0.0.0.0"', "assemblyIdentity version=""$Version.0""") |
        Set-Content build\App.manifest -Encoding utf8
    $worker = @('/t:winexe','updater\Swap.cs')
    Invoke-FileshrdStep $compiler ($flags + @('/out:build\Swap.exe') + $worker)
    $sources = @('build\Version.cs') + @(Get-ChildItem -LiteralPath src -Filter '*.cs' -File | Sort-Object Name | ForEach-Object { $_.FullName })
    Invoke-FileshrdStep $compiler ($flags + $resources + @('/t:winexe','/out:dist\fileshrd.exe','/main:Fileshrd.Program') + $sources)
    $fileVersion = [Reflection.AssemblyName]::GetAssemblyName("$PSScriptRoot\dist\fileshrd.exe").Version
    if ($fileVersion.ToString(3) -ne $Version) { throw 'Version mismatch in compiled app' }
    Copy-Item -LiteralPath LICENSE,CREDITS.txt -Destination dist -Force
    $checksum = (Get-FileHash -LiteralPath dist\fileshrd.exe -Algorithm SHA256).Hash.ToLowerInvariant()
    "$checksum  fileshrd.exe" | Set-Content -LiteralPath dist\SHA256SUMS -Encoding ascii
    Write-Output "Built dist\fileshrd.exe ($checksum)"

    if ($Test -or $Media -or $Live) {
        & "$PSScriptRoot\tests\UpdateTests.ps1" -Compiler $compiler -Flags $flags
        $checks = @('/t:exe','/out:build\InterfaceTests.exe','/main:Fileshrd.InterfaceTests','tests\InterfaceTests.cs')
        Invoke-FileshrdStep $compiler ($flags + $resources + $checks + $sources)
        $checks = @('/t:exe','/out:build\EngineTests.exe','/main:Fileshrd.EngineTests','tests\EngineTests.cs')
        Invoke-FileshrdStep $compiler ($flags + $checks + $sources)
        $checks = @('/t:exe','/out:build\Setup.exe','/main:Fileshrd.Setup','tests\Setup.cs')
        Invoke-FileshrdStep $compiler ($flags + $checks + $sources)
        if (!$ToolHome) { $ToolHome = Join-Path $PSScriptRoot 'build\test-home' }
        $ToolHome = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ToolHome)
        Push-Location -LiteralPath build
        try {
            Invoke-FileshrdStep '.\EngineTests.exe' @('unit')
            Invoke-FileshrdStep '.\InterfaceTests.exe' @()
            if ($Media -or $Live) {
                Invoke-FileshrdStep '.\Setup.exe' @($ToolHome)
                $fixtures = Join-Path 'fixtures' ([guid]::NewGuid().ToString('N'))
                Invoke-FileshrdStep '.\EngineTests.exe' @($fixtures,(Join-Path $ToolHome 'tools-2'))
            }
            if ($Live) { Invoke-FileshrdStep '.\InterfaceTests.exe' @($ToolHome) }
        } finally { Pop-Location }
    }
} finally { Pop-Location }
