#requires -Version 5.1
<#
真实窗口冒烟验收：启动 build\PlotScriptStudio.exe，用一个小脚本走一遍
运行 -> 暂停 -> 单步 -> 继续 -> 绘制完成，并检查状态文本与暂停期间进度不变。
结果写入 tests\ui-acceptance-report.txt。
用法：powershell -ExecutionPolicy Bypass -File .\tests\ui-acceptance.ps1
#>
param(
    [string]$Exe = '',
    [int]$TimeoutSec = 20
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Exe)) { $Exe = Join-Path $root 'build\PlotScriptStudio.exe' }
if (-not (Test-Path -LiteralPath $Exe)) { throw "找不到程序：$Exe" }

Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
# 某些宿主把 TEMP 指向不可写的 C:\WINDOWS\TEMP；Add-Type 需要可写临时目录。
$env:TEMP = Join-Path $env:LOCALAPPDATA 'Temp'
$env:TMP = $env:TEMP
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class PlotScriptUiNative {
    [DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
}
"@

function Get-WindowRoot($proc) {
    for ($i = 0; $i -lt 75; $i++) {
        Start-Sleep -Milliseconds 200
        $proc.Refresh()
        if ($proc.MainWindowHandle -ne 0 -and $proc.MainWindowTitle) {
            return [System.Windows.Automation.AutomationElement]::FromHandle($proc.MainWindowHandle)
        }
    }
    throw '窗口没有出现。'
}

function Find-UiByName($rootElement, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)
    return $rootElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
}

function Invoke-UiButton($rootElement, [string]$name) {
    $element = Find-UiByName $rootElement $name
    if ($null -eq $element) { throw "找不到控件：$name" }
    $hwnd = [IntPtr]$element.Current.NativeWindowHandle
    if ($hwnd -eq [IntPtr]::Zero) { throw "控件没有窗口句柄：$name" }
    [PlotScriptUiNative]::SendMessage($hwnd, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
}

function Find-StatusLike($rootElement, [string]$pattern) {
    $all = $rootElement.FindAll(
        [System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($element in $all) {
        $name = $element.Current.Name
        if ($name -and ($name -like $pattern)) { return $name }
    }
    return $null
}

function Wait-StatusLike($rootElement, [string]$pattern, [int]$Seconds) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    do {
        $found = Find-StatusLike $rootElement $pattern
        if ($found) { return $found }
        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $deadline)
    throw "等待状态超时：$pattern"
}

function Wait-UiElement($rootElement, [string]$name, [int]$Seconds) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    do {
        $found = Find-UiByName $rootElement $name
        if ($found) { return $found }
        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $deadline)
    throw "等待控件超时：$name"
}

$scriptPath = Join-Path $PSScriptRoot ('ui-acceptance-' + [guid]::NewGuid().ToString('N') + '.pscript')
$scriptText = @"
CANVAS 800 400
COLOR #33ccff
WIDTH 10
SPEED 50
PEN UP
MOVE 100 50
PEN DOWN
LINE 700 50
LINE 700 60
PEN UP
"@
[System.IO.File]::WriteAllText($scriptPath, $scriptText, (New-Object System.Text.UTF8Encoding($false)))

$proc = $null
$lines = New-Object System.Collections.Generic.List[string]
$lines.Add('PlotScriptStudio UI acceptance')
$lines.Add('Time: ' + (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'))
$exeDisplay = $Exe
if ($Exe.StartsWith($root, [System.StringComparison]::OrdinalIgnoreCase)) {
    $exeDisplay = ($Exe.Substring($root.Length) -replace '^[\\/]+', '')
}
$lines.Add('Exe: ' + $exeDisplay)
$lines.Add('ExeSHA256: ' + (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash)

try {
    $proc = Start-Process -FilePath $Exe -ArgumentList @('"' + $scriptPath + '"') -PassThru
    $rootElement = Get-WindowRoot $proc
    [void](Wait-UiElement $rootElement '▶  运行' 10)
    Start-Sleep -Milliseconds 300

    Invoke-UiButton $rootElement '▶  运行'
    $running = Wait-StatusLike $rootElement '正在按指令绘制*' $TimeoutSec
    $lines.Add('run: ' + $running)

    Start-Sleep -Milliseconds 350
    Invoke-UiButton $rootElement '暂停'
    $paused = Wait-StatusLike $rootElement '已暂停*' $TimeoutSec
    $lines.Add('pause: ' + $paused)

    $progressBefore = Wait-StatusLike $rootElement '进度 *' $TimeoutSec
    Start-Sleep -Milliseconds 600
    $progressAfter = Find-StatusLike $rootElement '进度 *'
    if ($progressBefore -ne $progressAfter) {
        throw "暂停期间进度发生变化：$progressBefore -> $progressAfter"
    }
    $lines.Add('pause frozen: ' + $progressAfter)

    Invoke-UiButton $rootElement '单步'
    $step = Wait-StatusLike $rootElement '单步暂停*' $TimeoutSec
    $lines.Add('step: ' + $step)

    Invoke-UiButton $rootElement '继续'
    $done = Wait-StatusLike $rootElement '绘制完成*' ([Math]::Max($TimeoutSec, 30))
    $lines.Add('done: ' + $done)
    if ($done -notlike '*2 段笔画*' -or $done -notlike '*0 次填充*') {
        throw "完成状态与测试脚本不符：$done"
    }

    $progressDone = Wait-StatusLike $rootElement '进度 100%*' $TimeoutSec
    $lines.Add('progress: ' + $progressDone)

    if (-not (Find-UiByName $rootElement '↻  再画一遍')) {
        throw '完成后没有找到“↻  再画一遍”按钮。'
    }
    $lines.Add('result: PASS')
    $lines | ForEach-Object { Write-Host $_ }
}
catch {
    $lines.Add('result: FAIL')
    $lines.Add('error: ' + $_.Exception.Message)
    $lines | ForEach-Object { Write-Host $_ }
    throw
}
finally {
    if ($proc -and -not $proc.HasExited) {
        [void]$proc.CloseMainWindow()
        if (-not $proc.WaitForExit(3000)) { $proc.Kill() }
    }
    try { Remove-Item -LiteralPath $scriptPath -Force -ErrorAction Stop } catch { }
    $reportPath = Join-Path $PSScriptRoot 'ui-acceptance-report.txt'
    [System.IO.File]::WriteAllLines($reportPath, $lines, (New-Object System.Text.UTF8Encoding($false)))
}
