param(
    [Parameter(Mandatory = $true)][string]$UnityPath,
    [Parameter(Mandatory = $true)][string]$ProjectPath,
    [Parameter(Mandatory = $true)][string]$LogFile,
    [string[]]$Arguments = @(),
    [int]$TimeoutSeconds = 1800,
    [ValidateRange(1,60)][int]$ExitTimeoutSeconds = 60,
    [switch]$Graphics
)

# 只等待并管理本次创建的进程。项目锁由 Unity 管理，不按名称扫描其他编辑器。
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $LogFile) { Remove-Item -LiteralPath $LogFile -Force }
New-Item -ItemType Directory -Path (Split-Path ([IO.Path]::GetFullPath($LogFile)) -Parent) -Force | Out-Null
$index = [array]::IndexOf($Arguments, '-testResults')
$report = if ($index -ge 0) { $Arguments[$index + 1] }
$device = if ($Graphics) { '-force-d3d11' } else { '-nographics' }
$arguments = @('-batchmode', $device, '-projectPath', $ProjectPath, '-logFile', $LogFile) + $Arguments
$quoted = $arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }
$start = @{ FilePath=$UnityPath; ArgumentList=($quoted -join ' '); PassThru=$true }
if ($env:OS -eq 'Windows_NT') { $start.WindowStyle = 'Hidden' }
$process = Start-Process @start
$timer = [Diagnostics.Stopwatch]::StartNew()
$exitDeadline = $TimeoutSeconds
$phase = 'running'
$reportTime = $null
$reportCpu = $null
$reportResult = $null
try {
    while (!$process.WaitForExit(1000)) {
        # 完整 XML 写入后给编辑器单独的收尾时间。编译和构建仍使用调用方的总超时。
        if ($report -and (Test-Path -LiteralPath $report)) {
            try {
                $xml = [xml](Get-Content -LiteralPath $report -Raw -Encoding UTF8)
                if ($xml.DocumentElement.Name -eq 'test-run') {
                    $phase = 'after-report'
                    $reportTime = $timer.Elapsed.TotalSeconds
                    $reportResult = $xml.DocumentElement.GetAttribute('result')
                    try { $reportCpu = $process.TotalProcessorTime.TotalSeconds } catch { $reportCpu = $null }
                    $exitDeadline = [Math]::Min([double]$TimeoutSeconds, $timer.Elapsed.TotalSeconds + $ExitTimeoutSeconds)
                    $report = $null
                }
            } catch [System.Management.Automation.PSInvalidCastException] {
                # 报告仍在写入，下一轮重试。
            }
        }
        if ($timer.Elapsed.TotalSeconds -ge $exitDeadline) {
            Write-Warning "Unity 超时 ($phase)，结束本次进程 $($process.Id)。日志 $LogFile"
            try {
                $process.Refresh()
                # 只记录固定里程碑，不把日志原文或工程路径写入诊断文件。
                $milestone = 'unknown'
                if (Test-Path -LiteralPath $LogFile) {
                    foreach ($line in (Get-Content -LiteralPath $LogFile -Tail 80 -ErrorAction SilentlyContinue)) {
                        if ($line -match 'Saving results to:') { $milestone = 'saving-results' }
                        elseif ($line -match 'Asset Pipeline Refresh:|Asset Pipeline Refresh [(]') { $milestone = 'asset-refresh' }
                        elseif ($line -match 'License Client channel disconnected') { $milestone = 'license-disconnected' }
                        elseif ($line -match 'Exiting without the bug reporter') { $milestone = 'exiting' }
                    }
                }
                [ordered]@{
                    lastMilestone = $milestone
                    reportResult = $reportResult
                    afterReportSeconds = if ($null -ne $reportTime) { [Math]::Round($timer.Elapsed.TotalSeconds - $reportTime, 2) }
                    afterReportCpuSeconds = if ($null -ne $reportCpu) { [Math]::Round($process.TotalProcessorTime.TotalSeconds - $reportCpu, 2) }
                    phase = $phase
                    device = $device
                    pid = $process.Id
                    elapsedSeconds = [Math]::Round($timer.Elapsed.TotalSeconds, 1)
                    cpuSeconds = [Math]::Round($process.TotalProcessorTime.TotalSeconds, 1)
                    workingSetBytes = $process.WorkingSet64
                    threads = @($process.Threads | Group-Object ThreadState | Select-Object Name,Count)
                } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$LogFile.timeout.json" -Encoding UTF8
            } catch { Write-Warning "无法记录进程状态 $($_.Exception.Message)" }
            return 124
        }
    }
    return [int]$process.ExitCode
}
finally {
    if (!$process.HasExited) { $process.Kill(); $process.WaitForExit() }
    $process.Dispose()
}
