param([string]$Dotnet = 'dotnet')

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$dependency = 'dist\hidmaestro'
$version = 'v2.4.2'
$archive = "HIDMaestro-$version.zip"
if (!(Test-Path (Join-Path $dependency 'HIDMaestro.Core.dll'))) {
    New-Item -ItemType Directory -Force $dependency | Out-Null
    if (!(Test-Path (Join-Path $dependency $archive))) {
        & gh release download $version --repo hifihedgehog/HIDMaestro --pattern $archive --dir $dependency
        if ($LASTEXITCODE -ne 0) { throw 'HIDMaestro download failed.' }
    }
    Expand-Archive -LiteralPath (Join-Path $dependency $archive) -DestinationPath $dependency -Force
}

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
& $Dotnet build jrets\Jrets211Bridge.csproj -c Release -o dist\jrets
if ($LASTEXITCODE -ne 0) { throw 'JRETS build failed.' }
Copy-Item (Join-Path $dependency 'LICENSE') 'dist\jrets\HIDMaestro-LICENSE.txt'
Copy-Item (Join-Path $dependency 'THIRD-PARTY-NOTICES.txt') 'dist\jrets\HIDMaestro-THIRD-PARTY-NOTICES.txt'
Copy-Item 'jrets\Jrets211Settings.cmd' 'dist\jrets\Jrets211Settings.cmd'
& dist\jrets\Jrets211Bridge.exe --self-test
if ($LASTEXITCODE -ne 0) { throw 'JRETS self-test failed.' }
