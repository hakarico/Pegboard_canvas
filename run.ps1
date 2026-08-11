$ErrorActionPreference = 'Stop'

$EnvironmentRoot = 'D:\E\environment'
$env:DOTNET_ROOT = Join-Path $EnvironmentRoot 'dotnet'
$env:DOTNET_ROOT_X64 = $env:DOTNET_ROOT
$env:DOTNET_CLI_HOME = Join-Path $EnvironmentRoot 'dotnet-cli-home'
$env:NUGET_PACKAGES = Join-Path $EnvironmentRoot 'nuget'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $EnvironmentRoot 'nuget-http-cache'
$env:Path = (Join-Path $env:DOTNET_ROOT '') + ';' + (Join-Path $env:DOTNET_ROOT 'tools') + ';' + $env:Path

$project = Join-Path $PSScriptRoot 'CanvasApp.Wpf.csproj'
$outputDirectory = Join-Path $PSScriptRoot 'bin\Debug\net10.0-windows'
$executable = Join-Path $outputDirectory 'CanvasApp.Wpf.exe'

& (Join-Path $env:DOTNET_ROOT 'dotnet.exe') build $project -c Debug --no-restore --nologo
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

if (-not (Test-Path -LiteralPath $executable)) {
    throw "WPF output was not found: $executable"
}

Push-Location $outputDirectory
try {
    & $executable
    if ($LASTEXITCODE -ne 0) {
        throw "Canvas exited with code $LASTEXITCODE."
    }
}
finally {
    Pop-Location
}
