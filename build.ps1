$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw '.NET Framework 4.8 compiler is required.' }
New-Item -ItemType Directory -Force dist | Out-Null
$sources = Get-ChildItem src -Filter *.cs | ForEach-Object FullName
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /out:dist/MetroBridge.exe /reference:System.Windows.Forms.dll,System.Drawing.dll,System.Runtime.Serialization.dll $sources
if ($LASTEXITCODE -ne 0) { throw 'Application build failed.' }
$core = @('src\Core.cs','src\Devices.cs','src\Engine.cs','src\SerialOutput.cs')
& $compiler /nologo /target:exe /platform:x64 /codepage:65001 /out:dist/MetroBridge.Tests.exe /reference:System.Runtime.Serialization.dll $core tests\Tests.cs
if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
& dist/MetroBridge.Tests.exe
if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }


& $compiler /nologo /target:exe /platform:x64 /codepage:65001 /out:dist/HidProbe.exe tests\HidProbe.cs
if ($LASTEXITCODE -ne 0) { throw 'HID diagnostic build failed.' }
