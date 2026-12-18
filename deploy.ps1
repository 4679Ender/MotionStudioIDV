# 构建并部署到用户插件目录，重启 neo-bpsys 后在后台侧栏出现「动效工坊」。
param(
    [string]$Configuration = 'Debug',
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$projectDir = $PSScriptRoot
$project = Join-Path $projectDir 'neo-bpsys-wpf.MotionStudio.csproj'
$outDir = Join-Path $projectDir "bin\$Configuration\net10.0-windows"
$pluginId = 'top.igal.bpsys.MotionStudio'
$target = Join-Path $env:APPDATA "neo-bpsys-wpf\Plugins\$pluginId"

if (-not $NoBuild) {
    dotnet build $project -c $Configuration
    if ($LASTEXITCODE -ne 0) { throw '构建失败，已中止部署。' }
}

New-Item -ItemType Directory -Force -Path $target | Out-Null

# 只拷插件自身产物；Core / WPF-UI / CommunityToolkit 由宿主提供，重复携带会导致类型身份冲突。
$files = @(
    'neo-bpsys-wpf.MotionStudio.dll',
    'neo-bpsys-wpf.MotionStudio.pdb',
    'manifest.yml',
    'icon.png'
)

foreach ($file in $files) {
    $source = Join-Path $outDir $file
    if (-not (Test-Path $source)) { $source = Join-Path $projectDir $file }
    if (-not (Test-Path $source)) { throw "缺少部署文件：$file" }
    Copy-Item $source (Join-Path $target $file) -Force
    Write-Host "已部署 $file" -ForegroundColor DarkGray
}

Write-Host "插件已部署到：$target" -ForegroundColor Green
Write-Host '重启 neo-bpsys-wpf 后，在后台侧栏「动效工坊」使用。' -ForegroundColor Green