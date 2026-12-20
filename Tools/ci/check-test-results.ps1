param(
    [Parameter(Mandatory = $true)][string]$Path,
    [ValidateRange(0, 2147483647)][int]$MinTotal = 0
)

# 保留参数名 MinTotal，按实际通过数校验下限。每份报告都必须有有效执行结果。
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Path)) { [Console]::Error.WriteLine("测试结果不存在：$Path"); exit 2 }
$item = Get-Item -LiteralPath $Path
if ($item.PSIsContainer) {
    $files = @(Get-ChildItem -LiteralPath $item.FullName -Filter '*.xml' -Recurse -File)
} else {
    $files = @($item)
}
if ($files.Count -eq 0) { [Console]::Error.WriteLine("目录中没有测试结果 XML：$Path"); exit 2 }

$passed = 0; $skipped = 0
foreach ($file in $files) {
    try {
        $xml = New-Object System.Xml.XmlDocument
        $xml.XmlResolver = $null
        $xml.Load($file.FullName)
    } catch { [Console]::Error.WriteLine("无法解析 XML：$($file.FullName)"); exit 2 }
    $run = $xml.DocumentElement
    if ($run.Name -cne 'test-run') { [Console]::Error.WriteLine("不是 NUnit 测试结果：$file"); exit 2 }
    $counts = foreach ($key in 'total', 'passed', 'failed', 'skipped', 'inconclusive') {
        $value = $run.GetAttribute($key)
        if ($value -notmatch '^[0-9]+$') { [Console]::Error.WriteLine("计数无效：$key ($file)"); exit 2 }
        [long]$value
    }
    $t, $p, $f, $s, $i = $counts
    $result = $run.GetAttribute('result')
    Write-Host "$($file.Name): total=$t passed=$p failed=$f skipped=$s inconclusive=$i result=$result"
    if ($t -ne ($p + $f + $s + $i)) { [Console]::Error.WriteLine("用例计数不一致：$file"); exit 2 }
    if ($result -cne 'Passed' -or $p -eq 0 -or $f -gt 0 -or $i -gt 0) {
        [Console]::Error.WriteLine("报告未通过、无通过用例或有不确定结果：$file")
        exit 1
    }
    $passed += $p
    $skipped += $s
}

Write-Host "汇总：passed=$passed skipped=$skipped"
if ($passed -lt $MinTotal) { [Console]::Error.WriteLine("通过数少于期望：$passed < $MinTotal"); exit 1 }
exit 0
