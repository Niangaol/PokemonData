# PokemonDex win-x64 发布脚本
# 用法: powershell -ExecutionPolicy Bypass -File tools\publish.ps1
# 产出: dist\win-x64\PokemonDex.exe (+依赖) 与 dist\win-x64\data（内置初始数据集）
$ErrorActionPreference = 'Stop'

$Root     = Split-Path -Parent $PSScriptRoot
$Dotnet   = Join-Path $env:LOCALAPPDATA 'dotnet\dotnet.exe'
if (-not (Test-Path $Dotnet)) { $Dotnet = 'dotnet' }

$App      = Join-Path $Root 'src\PokemonDex.App\PokemonDex.App.csproj'
$Out      = Join-Path $Root 'dist\win-x64'
$DataSrc  = Join-Path $Root 'pokemon-dataset-zh-main\pokemon-dataset-zh-main\data'
$DataDst  = Join-Path $Out 'data'
$Zip      = Join-Path $Root 'PokemonDex-win-x64.zip'

Write-Host "==> dotnet publish (win-x64, self-contained)"
& $Dotnet publish $App -c Release -r win-x64 --self-contained true -o $Out --nologo
if ($LASTEXITCODE -ne 0) { throw "publish failed" }

if (Test-Path $DataDst) { Remove-Item $DataDst -Recurse -Force }
Write-Host "==> 拷贝数据集 -> $DataDst"
Copy-Item $DataSrc $DataDst -Recurse -Force

if (Test-Path $Zip) { Remove-Item $Zip -Force }
Write-Host "==> 打包 $Zip"
Compress-Archive -Path (Join-Path $Out '*') -DestinationPath $Zip -CompressionLevel Optimal

$exeSize  = (Get-Item (Join-Path $Out 'PokemonDex.exe')).Length / 1MB
$zipSize  = (Get-Item $Zip).Length / 1MB
Write-Host ("==> 完成: PokemonDex.exe {0:N1} MB, zip {1:N1} MB" -f $exeSize, $zipSize)
