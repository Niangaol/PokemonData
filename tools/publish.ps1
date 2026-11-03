# PokemonDex Web 自包含发布（win-x64）
# 用法: powershell -ExecutionPolicy Bypass -File tools\publish.ps1
param(
    [switch]$SkipFrontend,
    [switch]$IncludeData
)
$ErrorActionPreference = 'Stop'

$Root     = Split-Path -Parent $PSScriptRoot
$Dotnet   = Join-Path $env:LOCALAPPDATA 'dotnet\dotnet.exe'
if (-not (Test-Path $Dotnet)) { $Dotnet = 'dotnet' }
$Frontend = Join-Path $Root 'web-frontend'
$Web      = Join-Path $Root 'src\PokemonDex.Web'
$Out      = Join-Path $Root 'publish\web-win-x64'
$Zip      = Join-Path $Root 'publish\PokemonDex-web-win-x64.zip'
$DataSrc  = Join-Path $Root 'pokemon-dataset-zh-main\pokemon-dataset-zh-main\data'
$CacheSrc = Join-Path $Root 'tools\cache'

if (-not $SkipFrontend) {
    Write-Host '==> frontend build -> src\PokemonDex.Web\wwwroot'
    Push-Location $Frontend
    npm run build
    if ($LASTEXITCODE -ne 0) { Pop-Location; throw 'frontend build failed' }
    Pop-Location
}

if (Test-Path $Out) { Remove-Item $Out -Recurse -Force }
Write-Host '==> dotnet publish (Web, win-x64, self-contained)'
& $Dotnet publish (Join-Path $Web 'PokemonDex.Web.csproj') -c Release -r win-x64 --self-contained true -o $Out --nologo
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

# 运行时缓存快照：应用会从程序目录 cache/ 读取
if (Test-Path $CacheSrc) {
    $CacheDst = Join-Path $Out 'cache'
    New-Item -ItemType Directory -Path $CacheDst -Force | Out-Null
    Copy-Item (Join-Path $CacheSrc 'champions.json') $CacheDst -Force
    foreach ($dir in @('clab', 'home')) {
        $src = Join-Path $CacheSrc $dir
        if (Test-Path $src) { Copy-Item $src (Join-Path $CacheDst $dir) -Recurse -Force }
    }
}

# 可选：把本地数据集（含图片）一起打包；否则应用首次启动会走设置页的下载导入
if ($IncludeData) {
    if (-not (Test-Path $DataSrc)) { throw "数据目录不存在: $DataSrc" }
    $DataDst = Join-Path $Out 'data'
    Write-Host "==> 拷贝数据集 -> $DataDst"
    Copy-Item $DataSrc $DataDst -Recurse -Force
}

if (Test-Path $Zip) { Remove-Item $Zip -Force }
Write-Host "==> 打包 $Zip"
Compress-Archive -Path (Join-Path $Out '*') -DestinationPath $Zip -CompressionLevel Optimal

$exe = Join-Path $Out 'PokemonDex.Web.exe'
if (Test-Path $exe) {
    $exeMB = (Get-Item $exe).Length / 1MB
    $zipMB = (Get-Item $Zip).Length / 1MB
    Write-Host ("==> 完成: exe {0:N1} MB, zip {1:N1} MB" -f $exeMB, $zipMB)
}
