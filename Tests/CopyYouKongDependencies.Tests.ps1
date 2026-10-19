#requires -Version 5.1
$ErrorActionPreference = 'Stop'
$dependencyScript = Join-Path (Split-Path $PSScriptRoot -Parent) 'YK_Ethercat\Copy-YouKongDependencies.ps1'
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('yk-dependencies-' + [guid]::NewGuid().ToString('N'))
$checks = 0

function Assert-Condition([bool] $Condition, [string] $Message)
{
    if (-not $Condition) { throw $Message }
    $script:checks++
}

function New-TestSdk([string] $Root, [string] $Architecture, [switch] $MissingCore, [string] $MissingNative)
{
    $nativeDirectory = Join-Path $Root ('lib\' + $Architecture)
    $includeDirectory = Join-Path $Root 'lib\include'
    New-Item -ItemType Directory -Path $nativeDirectory, $includeDirectory -Force | Out-Null
    # 只构造供文件收集验证的 PE 头，测试不加载 DLL 或连接 Runtime。
    $machine = if ($Architecture -eq 'x64') { 0x8664 } else { 0x014c }
    foreach ($name in @('YKCat2.dll', 'NoSys.dll', 'YKCatN.dll', 'YKGroup.dll', 'YKMath2.dll', 'NoExt.dll', 'Runtime.dll'))
    {
        if (($MissingCore -and $name -eq 'NoSys.dll') -or $name -eq $MissingNative) { continue }
        $bytes = New-Object byte[] 256
        $bytes[0] = 0x4d; $bytes[1] = 0x5a
        [BitConverter]::GetBytes([int]128).CopyTo($bytes, 60)
        [BitConverter]::GetBytes([uint32]0x4550).CopyTo($bytes, 128)
        [BitConverter]::GetBytes([uint16]$machine).CopyTo($bytes, 132)
        [Text.Encoding]::UTF8.GetBytes($name).CopyTo($bytes, 160)
        [IO.File]::WriteAllBytes((Join-Path $nativeDirectory $name), $bytes)
    }
    [IO.File]::WriteAllText((Join-Path $includeDirectory 'NoSys.Net.dll'), 'managed-test-data')
    [IO.File]::WriteAllText((Join-Path $includeDirectory 'YKCat2.Net.dll'), 'must-not-copy')
}

function Assert-Rejected([scriptblock] $Action, [string] $Message)
{
    $failed = $false
    try
    {
        & $Action | Out-Null
    }
    catch
    {
        $failed = $true
    }
    Assert-Condition $failed $Message
}

$sdk = Join-Path $testRoot 'sdk'
$destination = Join-Path $testRoot 'application [测试 空格]'
New-TestSdk $sdk 'x64'
New-TestSdk $sdk 'x86'
# 在隔离目录运行默认收集，确认两种位数都进入 Dlls 且不会写入源码目录。
$defaultScript = Join-Path $testRoot 'Copy-YouKongDependencies.ps1'
Copy-Item -LiteralPath $dependencyScript -Destination $defaultScript
foreach ($architecture in @('x64', 'x86'))
{
    $defaultFiles = @(& $defaultScript -SdkDirectory $sdk -Architecture $architecture)
    $defaultDirectory = Join-Path $testRoot ('Dlls\' + $architecture)
    Assert-Condition ($defaultFiles.Count -eq 8) '默认收集应包含完整依赖。'
    foreach ($file in $defaultFiles)
    {
        Assert-Condition ([IO.Path]::GetDirectoryName($file.Destination) -eq $defaultDirectory) '默认依赖应放在 Dlls 对应位数目录。'
    }
}
Assert-Condition (-not (Test-Path -LiteralPath (Join-Path $testRoot 'Dependencies'))) '默认收集不应创建旧 Dependencies 目录。'
$copied = @(& $dependencyScript -SdkDirectory $sdk -Architecture x64 -DestinationDirectory $destination)
Assert-Condition ($copied.Count -eq 8) '应收集七个原生 DLL 和 NoSys.Net.dll。'
Assert-Condition (-not (Test-Path -LiteralPath (Join-Path $destination 'YKCat2.Net.dll'))) '不得混入重复定义接口的托管程序集。'
foreach ($file in $copied)
{
    Assert-Condition (Test-Path -LiteralPath $file.Destination -PathType Leaf) '依赖未复制到指定目录。'
    Assert-Condition ((Get-FileHash -LiteralPath $file.Source).Hash -eq (Get-FileHash -LiteralPath $file.Destination).Hash) '复制内容与 SDK 源文件不一致。'
}
$repeated = @(& $dependencyScript -SdkDirectory $sdk -Architecture x64 -DestinationDirectory $destination)
Assert-Condition (@($repeated | Where-Object Copied).Count -eq 0) '相同 DLL 应跳过，避免重复覆盖已加载文件。'
Assert-Rejected { & $dependencyScript -SdkDirectory $sdk -Architecture x86 -DestinationDirectory $destination } '不得在同一目录混入不同位数的 DLL。'
Assert-Rejected { & $dependencyScript -SdkDirectory $sdk -DestinationDirectory (Join-Path $sdk 'target') } '不得覆盖 SDK 安装目录。'
$x86Destination = Join-Path $testRoot 'application-x86'
$x86 = @(& $dependencyScript -SdkDirectory $sdk -Architecture x86 -DestinationDirectory $x86Destination)
Assert-Condition ($x86.Count -eq 8) 'x86 收集应完整。'
$badSdk = Join-Path $testRoot 'missing-sdk'
New-TestSdk $badSdk 'x64' -MissingCore
$missingDestination = Join-Path $testRoot 'not-created'
Assert-Rejected { & $dependencyScript -SdkDirectory $badSdk -DestinationDirectory $missingDestination } '核心库缺失必须报错。'
Assert-Condition (-not (Test-Path -LiteralPath $missingDestination)) '源包验证失败前不得创建目标目录或复制部分文件。'
$transitiveSdk = Join-Path $testRoot 'missing-transitive'
New-TestSdk $transitiveSdk 'x64' -MissingNative 'YKGroup.dll'
Assert-Rejected { & $dependencyScript -SdkDirectory $transitiveSdk -DestinationDirectory (Join-Path $testRoot 'transitive-target') } '传递依赖缺失必须报错。'
$invalidSdk = Join-Path $testRoot 'invalid-sdk'
New-TestSdk $invalidSdk 'x64'
[IO.File]::WriteAllText((Join-Path $invalidSdk 'lib\x64\YKCatN.dll'), 'invalid PE')
Assert-Rejected { & $dependencyScript -SdkDirectory $invalidSdk -DestinationDirectory (Join-Path $testRoot 'invalid-target') } '原生库损坏必须报错。'
Write-Host ("依赖脚本测试通过：{0} 项检查；临时数据：{1}" -f $checks, $testRoot)
