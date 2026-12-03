$ErrorActionPreference = 'Stop'

$compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (-not (Test-Path $compilerPath)) {
    $compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
}
if (-not (Test-Path $compilerPath)) {
    throw 'The Windows .NET Framework C# compiler was not found.'
}

$launcherSourcePath = Join-Path $PSScriptRoot 'RogueLauncher.cs'
$hudSourcePath = Join-Path $PSScriptRoot 'GameHudOverlay.cs'
$dumpSourcePath = Join-Path $PSScriptRoot 'ProcessMemoryDump.cs'
$manifestPath = Join-Path $PSScriptRoot 'app.manifest'
$iconPath = Join-Path $PSScriptRoot 'RogueLauncher.ico'
$outputPath = Join-Path $PSScriptRoot 'RogueLauncher.exe'

$compilerArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:x86',
    '/optimize+',
    "/win32manifest:$manifestPath",
    "/win32icon:$iconPath",
    "/out:$outputPath",
    '/r:System.Windows.Forms.dll',
    '/r:System.Drawing.dll',
    '/r:System.Core.dll',
    $launcherSourcePath,
    $hudSourcePath,
    $dumpSourcePath
)
& $compilerPath @compilerArgs
if ($LASTEXITCODE -ne 0) {
    throw "RogueLauncher build failed with exit code $LASTEXITCODE."
}

Write-Output "Built $outputPath"






