param(
    [Parameter(Mandatory = $true)][string]$ProjectPath,
    [string]$PackagePath = '',
    [string]$TargetFolder = 'Assets/upanda-framework'
)

# 把本包镜像到宿主的 Unity 工程里（用于 CI / 本地验证“以包形式导入”的编译与测试）。
# 只删除目标包目录内的内容，不碰宿主工程其他资源。

$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Resolve-Path -LiteralPath $ProjectPath).Path)
$versionFile = Join-Path $project 'ProjectSettings/ProjectVersion.txt'
if (-not (Test-Path $versionFile)) { throw "不是 Unity 工程（缺少 ProjectSettings/ProjectVersion.txt）：$project" }

if ([string]::IsNullOrEmpty($PackagePath)) { $PackagePath = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path }
$package = [IO.Path]::GetFullPath((Resolve-Path -LiteralPath $PackagePath).Path)
if (-not (Test-Path (Join-Path $package 'package.json'))) { throw "包目录缺少 package.json：$package" }

# 镜像会移除目标中的过期文件，先验证路径边界和安装方式。
$sep = [IO.Path]::DirectorySeparatorChar
$comparison = [StringComparison]::OrdinalIgnoreCase
if (($project + $sep).StartsWith($package + $sep, $comparison) -or
    ($package + $sep).StartsWith($project + $sep, $comparison)) {
    throw '框架和宿主工程应检出到独立目录'
}
$target = [IO.Path]::GetFullPath((Join-Path $project $TargetFolder))
$assets = Join-Path $project 'Assets'
if (!$target.StartsWith($assets + $sep, $comparison) -or $target.TrimEnd($sep) -eq $assets) {
    throw "同步目标必须是 Assets 下的子目录：$target"
}
for ($dir = [IO.DirectoryInfo]$target; $dir -and $dir.FullName -ne $project; $dir = $dir.Parent) {
    if ($dir.Exists -and ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "同步路径含链接：$dir" }
}
if (Test-Path -LiteralPath "$target/.git") { throw "不能镜像到 Git 工作树：$target" }
$manifest = Join-Path $project 'Packages/manifest.json'
if ((Test-Path -LiteralPath "$project/Packages/com.upanda.framework") -or
    ((Test-Path -LiteralPath $manifest) -and (Get-Content -LiteralPath $manifest -Raw -Encoding UTF8 | ConvertFrom-Json).dependencies.'com.upanda.framework')) {
    throw '宿主已安装 UPanda UPM 包，请勿重复导入源码'
}
New-Item -ItemType Directory -Path $target -Force | Out-Null
# 只排除包根缓存，保留 ShaderLibrary/Library 下已入库的资源与组件。
$cacheDirs = @('Library','Temp','Logs','obj') | ForEach-Object { Join-Path $package $_ }
robocopy $package $target /MIR /XJ /R:1 /W:1 /XD '.git' @cacheDirs /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "同步包失败（robocopy exit $LASTEXITCODE）" }
Write-Host "已同步 $package -> $target"
