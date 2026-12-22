#requires -Version 7.0
# 对比完整安装的 Editor 运行时程序集。默认严格模式要求新输入后端和 Cinemachine 均已编译。
param(
    [Parameter(Mandatory)][string]$Assemblies,
    [Parameter(Mandatory)][string]$CecilPath,
    [string]$Baseline = (Join-Path $PSScriptRoot '../../Documentation~/PublicAPI.txt'),
    [switch]$LegacyInputOnly,
    [switch]$WithoutCinemachine,
    [switch]$WriteBaseline
)

$ErrorActionPreference = 'Stop'
if ($WriteBaseline -and ($LegacyInputOnly -or $WithoutCinemachine)) {
    throw '仅完整输入及 Cinemachine 组合可生成基线。'
}
$cecil = (Get-Item -LiteralPath $CecilPath).FullName
$folder = (Get-Item -LiteralPath $Assemblies).FullName
$target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Baseline)
Add-Type -Path $cecil
Add-Type -ReferencedAssemblies $cecil,mscorlib,System.Collections,System.Linq -TypeDefinition (
    Get-Content -LiteralPath "$PSScriptRoot/PublicApi.cs.txt" -Encoding UTF8 -Raw)

# 遍历仓库中的声明，避免目录内恰好缺 DLL 时漏检，也避免采集其他包和宿主的代码。
[string[]]$names = foreach ($file in Get-ChildItem -LiteralPath "$PSScriptRoot/../../Runtime" -Recurse -Filter '*.asmdef' -File) {
    $asm = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
    if ($asm.name -match '^UPandaGF\.Samples(\.|$)' -or
        ($asm.includePlatforms.Count -eq 1 -and $asm.includePlatforms -contains 'Editor')) { continue }
    $asm.name
}
if (!$names -or ($names | Group-Object | Where-Object Count -gt 1)) { throw '运行时程序集声明缺失或重名。' }
[Array]::Sort($names, [StringComparer]::Ordinal)
$actual = [Collections.Generic.List[string]]::new()
$checked = 0
foreach ($name in $names) {
    $path = Join-Path $folder "$name.dll"
    if ($WithoutCinemachine -and $name -ceq 'UPandaGF.Cinemachine') {
        if (Test-Path -LiteralPath $path) { throw '存在 Cinemachine 适配程序集，请移除 -WithoutCinemachine。' }
        continue
    }
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "缺少运行时程序集 $path" }
    $actual.AddRange([UPandaPublicApi]::Read($path, $name))
    $checked++
}
# 这两个完整类型受 ENABLE_INPUT_SYSTEM 保护。不得放宽 Core 其他成员的检查。
$inputTypes = 'UPandaGF.Core | UPandaGF.InputSystemBackend | ', 'UPandaGF.Core | UPandaGF.InputKeyMapping | '
foreach ($prefix in $inputTypes) {
    $found = $actual.Exists([Predicate[string]]{ param($line) $line.StartsWith($prefix, [StringComparison]::Ordinal) })
    if ($found -eq $LegacyInputOnly.IsPresent) { throw "输入后端与选项不符 $prefix 仅纯旧输入宿主可使用 -LegacyInputOnly。" }
}
Write-Host "运行时程序集 $checked 个，签名 $($actual.Count) 条，旧输入限定 $LegacyInputOnly，排除 Cinemachine $WithoutCinemachine"

if ($WriteBaseline) {
    [IO.File]::WriteAllText($target, ($actual -join "`n") + "`n", [Text.UTF8Encoding]::new($false))
    Write-Host "已生成 $target，请检查新增和删除的签名。"
    exit 0
}

# 只有用户明确指定且宿主确实缺少对应能力时才过滤预期签名，实际签名始终全部参与对比。
$expected = [Collections.Generic.List[string]]::new()
foreach ($line in [IO.File]::ReadAllLines($target)) {
    if ($LegacyInputOnly -and ($line.StartsWith($inputTypes[0], [StringComparison]::Ordinal) -or
                              $line.StartsWith($inputTypes[1], [StringComparison]::Ordinal))) { continue }
    if ($WithoutCinemachine -and $line.StartsWith('UPandaGF.Cinemachine | ', [StringComparison]::Ordinal)) { continue }
    $expected.Add($line)
}
if (![Linq.Enumerable]::SequenceEqual($expected, $actual, [StringComparer]::Ordinal)) {
    $old = [Collections.Generic.HashSet[string]]::new($expected, [StringComparer]::Ordinal)
    $new = [Collections.Generic.HashSet[string]]::new($actual, [StringComparer]::Ordinal)
    foreach ($line in $expected) { if (!$new.Contains($line)) { [Console]::Error.WriteLine("- $line") } }
    foreach ($line in $actual) { if (!$old.Contains($line)) { [Console]::Error.WriteLine("+ $line") } }
    [Console]::Error.WriteLine("公开 API 与基线不一致，请核对签名、重复行及顺序。")
    exit 1
}
Write-Host '公开 API 与基线一致。'
exit 0
