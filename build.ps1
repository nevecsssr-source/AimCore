$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root 'publish'

dotnet publish (Join-Path $root 'src\AimCore.csproj') -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:DebugType=None -p:EnableCompressionInSingleFile=true -o $out
Copy-Item (Join-Path $out 'AimCore.exe') (Join-Path $root 'AimCore.exe') -Force
Remove-Item $out -Recurse -Force
Write-Host 'Built:' (Join-Path $root 'AimCore.exe')
