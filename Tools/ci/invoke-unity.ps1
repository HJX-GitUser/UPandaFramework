param(
    [Parameter(Mandatory = $true)][string]$UnityPath,
    [Parameter(Mandatory = $true)][string]$ProjectPath,
    [Parameter(Mandatory = $true)][string]$LogFile,
    [string[]]$Arguments = @(),
    [int]$TimeoutSeconds = 1800
)

# 只等待并管理本次创建的进程。项目锁由 Unity 管理，不按名称扫描其他编辑器。
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $LogFile) { Remove-Item -LiteralPath $LogFile -Force }
New-Item -ItemType Directory -Path (Split-Path ([IO.Path]::GetFullPath($LogFile)) -Parent) -Force | Out-Null
$index = [array]::IndexOf($Arguments, '-testResults')
$report = if ($index -ge 0) { $Arguments[$index + 1] }
$arguments = @('-batchmode', '-nographics', '-projectPath', $ProjectPath, '-logFile', $LogFile) + $Arguments
$quoted = $arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }
$process = Start-Process -FilePath $UnityPath -ArgumentList ($quoted -join ' ') -PassThru -WindowStyle Hidden
$timer = [Diagnostics.Stopwatch]::StartNew()
$exitDeadline = $TimeoutSeconds
try {
    while (!$process.WaitForExit(1000)) {
        # 完整 XML 写入后给编辑器单独的收尾时间。编译和构建仍使用调用方的总超时。
        if ($report -and (Test-Path -LiteralPath $report)) {
            try {
                $xml = [xml](Get-Content -LiteralPath $report -Raw -Encoding UTF8)
                if ($xml.DocumentElement.Name -eq 'test-run') {
                    $exitDeadline = [Math]::Min([double]$TimeoutSeconds, $timer.Elapsed.TotalSeconds + 60)
                    $report = $null
                }
            } catch [System.Management.Automation.PSInvalidCastException] {
                # 报告仍在写入，下一轮重试。
            }
        }
        if ($timer.Elapsed.TotalSeconds -ge $exitDeadline) {
            Write-Warning "Unity 超时，结束本次进程 $($process.Id)。日志 $LogFile"
            return 124
        }
    }
    return [int]$process.ExitCode
}
finally {
    if (!$process.HasExited) { $process.Kill(); $process.WaitForExit() }
    $process.Dispose()
}
