#requires -Version 5.1
<#
.SYNOPSIS
收集优易控托管及对应位数的原生依赖，不连接控制器或修改 SDK 安装目录。
.EXAMPLE
.\Copy-YouKongDependencies.ps1
.EXAMPLE
.\Copy-YouKongDependencies.ps1 -Architecture x86 -DestinationDirectory 'H:\Application'
#>
[CmdletBinding()]
param(
    [string] $SdkDirectory = 'D:\YouKong\ProCon',
    [ValidateSet('x64', 'x86')]
    [string] $Architecture = 'x64',
    [string] $DestinationDirectory
)

$ErrorActionPreference = 'Stop'

function Get-NativeMachine([string] $Path)
{
    $stream = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
    $reader = New-Object IO.BinaryReader($stream)
    try
    {
        if ($stream.Length -lt 64 -or $reader.ReadUInt16() -ne 0x5a4d)
        {
            throw "原生库不是有效的 Windows PE 文件：$Path"
        }
        $stream.Position = 60
        $peOffset = $reader.ReadInt32()
        if ($peOffset -lt 64 -or $peOffset -gt $stream.Length - 6)
        {
            throw "原生库 PE 头损坏：$Path"
        }
        $stream.Position = $peOffset
        if ($reader.ReadUInt32() -ne 0x4550)
        {
            throw "原生库 PE 签名无效：$Path"
        }
        return $reader.ReadUInt16()
    }
    finally
    {
        $reader.Dispose()
    }
}

$sdkRoot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($SdkDirectory)
if ([string]::IsNullOrWhiteSpace($DestinationDirectory))
{
    $DestinationDirectory = Join-Path $PSScriptRoot ('Dependencies\' + $Architecture)
}
$destinationRoot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($DestinationDirectory)
$sdkPrefix = $sdkRoot.TrimEnd([char[]]'\/') + [IO.Path]::DirectorySeparatorChar
if ($destinationRoot.TrimEnd([char[]]'\/').Equals($sdkRoot.TrimEnd([char[]]'\/'), [StringComparison]::OrdinalIgnoreCase) -or
    $destinationRoot.StartsWith($sdkPrefix, [StringComparison]::OrdinalIgnoreCase))
{
    throw '目标目录不能位于 SDK 安装目录内，请选择依赖目录或程序输出目录。'
}
if ((Test-Path -LiteralPath $destinationRoot) -and -not (Test-Path -LiteralPath $destinationRoot -PathType Container))
{
    throw "目标路径不是文件夹：$destinationRoot"
}

$nativeDirectory = Join-Path $sdkRoot ('lib\' + $Architecture)
$managedLibrary = Join-Path $sdkRoot 'lib\include\NoSys.Net.dll'
$requiredNativeNames = @('YKCat2.dll', 'NoSys.dll', 'YKCatN.dll', 'YKGroup.dll', 'YKMath2.dll', 'NoExt.dll', 'Runtime.dll')
$requiredFiles = @($managedLibrary) + @($requiredNativeNames | ForEach-Object { Join-Path $nativeDirectory $_ })
foreach ($required in $requiredFiles)
{
    if (-not (Test-Path -LiteralPath $required -PathType Leaf))
    {
        throw "缺少优易控依赖库：$required"
    }
}

# 收集该位数目录的整套原生库，保留 SDK 同目录的传递依赖，避免仅复制 YKCat2.dll。
$nativeFiles = @(Get-ChildItem -LiteralPath $nativeDirectory -Filter '*.dll' -File | Sort-Object Name)
$expectedMachine = if ($Architecture -eq 'x64') { 0x8664 } else { 0x014c }
foreach ($native in $nativeFiles)
{
    if ((Get-NativeMachine $native.FullName) -ne $expectedMachine)
    {
        throw "SDK 原生库位数与 $Architecture 不一致：$($native.FullName)"
    }
    $existing = Join-Path $destinationRoot $native.Name
    if ((Test-Path -LiteralPath $existing -PathType Leaf) -and (Get-NativeMachine $existing) -ne $expectedMachine)
    {
        throw "目标目录已存在其他位数的原生库，请选择独立目录：$existing"
    }
}

# YKCat2 由项目内源文件编译，不复制 YKCat2.Net.dll，避免同名接口重复定义。
$sourceFiles = @((Get-Item -LiteralPath $managedLibrary)) + $nativeFiles
foreach ($file in $sourceFiles)
{
    $target = Join-Path $destinationRoot $file.Name
    if (Test-Path -LiteralPath $target -PathType Container)
    {
        throw "目标目录中已存在与 DLL 同名的文件夹：$target"
    }
}

# 所有源文件和目标位数验证完成后再开始复制，验证失败不会留下半套依赖。
[IO.Directory]::CreateDirectory($destinationRoot) | Out-Null
foreach ($file in $sourceFiles)
{
    $target = Join-Path $destinationRoot $file.Name
    $copied = $true
    if ((Test-Path -LiteralPath $target -PathType Leaf) -and
        (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash)
    {
        # 相同文件无需覆盖，允许程序已加载 DLL 时重复执行收集。
        $copied = $false
    }
    else
    {
        [IO.File]::Copy($file.FullName, $target, $true)
    }
    [pscustomobject]@{
        FileName = $file.Name
        Source = $file.FullName
        Destination = $target
        Copied = $copied
    }
}
Write-Host ("已收集 {0} 个优易控依赖（{1}）：{2}" -f $sourceFiles.Count, $Architecture, $destinationRoot)
