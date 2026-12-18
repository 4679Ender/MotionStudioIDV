# 部署最新构建并重启 neo-bpsys-wpf
# 用途：宿主运行时插件 DLL 被占用，必须先关闭进程再覆盖。
# 用法：在 PowerShell 里执行  .\deploy-and-restart.ps1
#      加 -NoRestart 则只关进程 + 覆盖文件，不自动启动。

[CmdletBinding()]
param(
    [switch]$NoRestart,
    [string]$ExePath = 'C:\Program Files\neo-bpsys-wpf\neo-bpsys-wpf.exe'
)

$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$bin = Join-Path $root 'bin\Debug\net10.0-windows'
$target = Join-Path $env:APPDATA 'neo-bpsys-wpf\Plugins\top.igal.bpsys.MotionStudio'
$files = @(
    'neo-bpsys-wpf.MotionStudio.dll',
    'neo-bpsys-wpf.MotionStudio.pdb',
    'manifest.yml',
    'icon.png'
)

$missing = $files | Where-Object {
    -not (Test-Path (Join-Path $bin $_)) -and -not (Test-Path (Join-Path $root $_))
}
if ($missing) {
    throw "构建产物缺失：$($missing -join ', ')。先执行 dotnet build .\neo-bpsys-wpf.MotionStudio.csproj -c Debug"
}

# 1) 关闭宿主
$procs = Get-Process neo-bpsys-wpf -ErrorAction SilentlyContinue
if ($procs) {
    Write-Host "关闭 neo-bpsys-wpf：$($procs.Id -join ', ')"
    foreach ($proc in $procs) { $proc.CloseMainWindow() | Out-Null }
    $deadline = (Get-Date).AddSeconds(12)
    while ((Get-Process neo-bpsys-wpf -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 400
    }
    $left = Get-Process neo-bpsys-wpf -ErrorAction SilentlyContinue
    if ($left) {
        Write-Host '主窗口未关闭，强制结束进程。'
        $left | Stop-Process -Force
        Start-Sleep -Seconds 2
    }
}
else {
    Write-Host '宿主未在运行。'
}

# 2) 覆盖插件文件
if (-not (Test-Path $target)) { New-Item -ItemType Directory -Path $target -Force | Out-Null }
foreach ($file in $files) {
    $source = Join-Path $bin $file
    if (-not (Test-Path $source)) { $source = Join-Path $root $file }
    Copy-Item $source (Join-Path $target $file) -Force
    Write-Host "已更新 $file"
}

# 3) 可选重启
if (-not $NoRestart) {
    if (Test-Path $ExePath) {
        Start-Process -FilePath $ExePath -WorkingDirectory (Split-Path $ExePath)
        Write-Host '已启动 neo-bpsys-wpf。'
    }
    else {
        Write-Warning "找不到 $ExePath，请手动启动。"
    }
}

Write-Host '完成。到「后台管理 → 动效工坊」重新为控件配置一次即可。'