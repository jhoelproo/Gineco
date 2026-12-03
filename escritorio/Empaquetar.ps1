[CmdletBinding()]
param(
    [string]$Salida = (Join-Path $PSScriptRoot 'bin/releases'),
    [string]$Dotnet = 'dotnet',
    [string]$DotnetVelopack = $Dotnet
)

$ErrorActionPreference = 'Stop'
$csproj = Join-Path $PSScriptRoot 'Gineco.csproj'
$version = ([xml](Get-Content -LiteralPath $csproj -Raw)).Project.PropertyGroup.Version
$publicado = Join-Path $PSScriptRoot ('bin/publicado-' + [guid]::NewGuid().ToString('N'))
$salidaAbsoluta = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Salida)

Push-Location (Join-Path $PSScriptRoot '..')
try {
    & $Dotnet tool restore
    if ($LASTEXITCODE) { throw 'No se pudo restaurar Velopack.' }
    $herramientas = Get-Content '.config/dotnet-tools.json' -Raw | ConvertFrom-Json
    $cacheNuget = & $Dotnet nuget locals global-packages --list
    if ($LASTEXITCODE) { throw 'No se pudo localizar la caché de NuGet.' }
    $cacheNuget = ($cacheNuget -split ': ', 2)[1].Trim()
    # Velopack 1.2.161 necesita el runtime de .NET 9 para leer los fotogramas del icono.
    $velopack = Join-Path $cacheNuget "vpk/$($herramientas.tools.vpk.version)/tools/net9.0/any/vpk.dll"
    & $Dotnet publish $csproj -c Release -r win-x64 --self-contained true -p:TreatWarningsAsErrors=true -p:DebugType=None -p:DebugSymbols=false -o $publicado
    if ($LASTEXITCODE) { throw 'No se pudo publicar Gineco.' }
    $empaquetado = @(
        '--packId', 'HospitalContreras.Gineco', '--packTitle', 'Gineco',
        '--packVersion', $version, '--packDir', $publicado, '--mainExe', 'Gineco.exe',
        '--icon', (Join-Path $PSScriptRoot 'Recursos/icono_salud.ico'),
        '--runtime', 'win-x64', '--outputDir', $salidaAbsoluta
    )
    & $DotnetVelopack $velopack pack @empaquetado
    if ($LASTEXITCODE) { throw 'No se pudo crear el instalador.' }
}
finally {
    Pop-Location
}
