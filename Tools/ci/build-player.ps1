param(
    [string]$UnityPath = $env:UNITY_PATH,
    [Parameter(Mandatory = $true)][string]$ProjectPath,
    [ValidateSet('StandaloneWindows64', 'Android', 'WebGL')][string]$Target = 'StandaloneWindows64',
    [string]$OutputPath = 'Build',
    [string]$LogPath = '',
    [string]$PackagePath = '',
    [int]$TimeoutSeconds = 3600,
    [switch]$SkipWarmup,
    [switch]$Development,
    [switch]$CheckOnly
)

# CI 构建入口：调用 FrameworkBuildPipeline.BuildFromCommandLine（内部用 EditorApplication.Exit 返回 0/1/2）。
# Windows/Android/WebGL 三种目标共用一套脚本；同步包后先做一次 -quit 预热编译，避免首次导入漏文件。

$ErrorActionPreference = 'Stop'
$project = (Resolve-Path $ProjectPath).Path
function Assert-PlayerFile([string]$File) {
    if (!(Test-Path -LiteralPath $File -PathType Leaf) -or !(Get-Item -LiteralPath $File).Length) {
        throw "产物缺失或为空：$File"
    }
}
function Test-PlayerOutput {
    $dir = if ([IO.Path]::IsPathRooted($OutputPath)) { $OutputPath } else { Join-Path $project $OutputPath }
    switch ($Target) {
        'StandaloneWindows64' {
            Assert-PlayerFile "$dir/UPandaGF.exe"
            Assert-PlayerFile "$dir/UnityPlayer.dll"
            if (!(Get-Item -LiteralPath "$dir/UPandaGF_Data/data.unity3d" -ErrorAction SilentlyContinue).Length) {
                Assert-PlayerFile "$dir/UPandaGF_Data/globalgamemanagers"
            }
        }
        'Android' { Assert-PlayerFile "$dir/UPandaGF.apk" }
        'WebGL' {
            Assert-PlayerFile "$dir/index.html"
            $files = Get-ChildItem -LiteralPath "$dir/Build" -File | Where-Object { $_.Length -gt 0 }
            foreach ($suffix in 'loader.js','framework.js','data','wasm') {
                $pattern = '\.' + [regex]::Escape($suffix) + '(\.(br|gz|unityweb))?$'
                if (!($files | Where-Object { $_.Name -cmatch $pattern })) { throw "WebGL 产物缺失或为空：$dir/Build/*.$suffix" }
            }
        }
    }
    Write-Host "产物检查通过：$dir"
}
if ($CheckOnly) { Test-PlayerOutput; exit 0 }

if ([string]::IsNullOrEmpty($LogPath)) { $LogPath = Join-Path (Get-Location) "build-$Target.log" }
$logFull = [System.IO.Path]::GetFullPath($LogPath)
New-Item -ItemType Directory -Path (Split-Path $logFull -Parent) -Force | Out-Null

if ([string]::IsNullOrEmpty($UnityPath) -or -not (Test-Path $UnityPath)) {
    throw "找不到 Unity 可执行文件。请用 -UnityPath 或环境变量 UNITY_PATH 指定：$UnityPath"
}

if ($PackagePath) {
    & (Join-Path $PSScriptRoot 'sync-package.ps1') -ProjectPath $project -PackagePath $PackagePath
    if (-not $SkipWarmup) {
        Write-Host '预热编译（同步后的第一次导入）...'
        $warmExit = & (Join-Path $PSScriptRoot 'invoke-unity.ps1') -UnityPath $UnityPath -ProjectPath $project `
            -LogFile "$logFull.warmup.log" -Arguments @('-quit') -TimeoutSeconds 900
        if ($warmExit -ne 0) { exit $warmExit }
    }
}

$env:UPANDA_BUILD_TARGET = $Target
$env:UPANDA_BUILD_OUTPUT = $OutputPath
$buildArgs = @('-buildTarget', $Target, '-executeMethod', 'UPandaGF.GFEditor.FrameworkBuildPipeline.BuildFromCommandLine')
if ($Development) { $buildArgs += '-upandaDevelopment' }
$exitCode = & (Join-Path $PSScriptRoot 'invoke-unity.ps1') -UnityPath $UnityPath -ProjectPath $project -LogFile $logFull `
    -Arguments $buildArgs -TimeoutSeconds $TimeoutSeconds

if ($exitCode -ne 0) {
    if (Test-Path $logFull) {
        Write-Host '构建失败，日志末尾：'
        Get-Content $logFull -Tail 40 | ForEach-Object { Write-Host $_ }
    }
    exit $exitCode
}

Test-PlayerOutput
exit 0
