#requires -Version 5.1
<#
.SYNOPSIS
生成三个启动程序的 Debug 运行版本和 Release 自包含发布版本，不启动程序或连接设备。
.EXAMPLE
.\Build-Versions.ps1
.EXAMPLE
.\Build-Versions.ps1 -Mode Publish -OutputDirectory 'H:\BuildPackages'
#>
[CmdletBinding()]
param(
    [ValidateSet('All', 'Runtime', 'Publish')]
    [string] $Mode = 'All',
    [string] $OutputDirectory,
    [string] $SdkDirectory = 'D:\YouKong\ProCon'
)

if ([string]::IsNullOrWhiteSpace($OutputDirectory))
{
    $OutputDirectory = Join-Path $PSScriptRoot 'artifacts'
}

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Invoke-DotNet([string[]] $Arguments)
{
    Write-Host ('dotnet ' + ($Arguments -join ' ')) -ForegroundColor Cyan
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0)
    {
        throw "dotnet 执行失败，退出码：$LASTEXITCODE。请查看 build.log，未生成成功标记。"
    }
}

function Copy-InitialConfiguration([string] $ProjectName, [string] $Destination)
{
    $source = Join-Path $PSScriptRoot ($ProjectName + '\Config')
    if (-not (Test-Path -LiteralPath $source -PathType Container))
    {
        return
    }
    # 只在本次新建目录中放入源码 JSON，不从 bin 目录带入现场配置、账户数据库或日志。
    foreach ($file in Get-ChildItem -LiteralPath $source -Filter '*.json' -File -Recurse)
    {
        $null = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
        $relative = $file.FullName.Substring($source.Length).TrimStart([char[]]'\/')
        $target = Join-Path (Join-Path $Destination 'Config') $relative
        $null = New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($target)) -Force
        Copy-Item -LiteralPath $file.FullName -Destination $target
    }
}

function Assert-ProgramOutput([string] $ProjectName, [string] $Destination, [bool] $SelfContained)
{
    $required = @("$ProjectName.exe", "$ProjectName.dll", "$ProjectName.deps.json", "$ProjectName.runtimeconfig.json")
    if ($ProjectName -ne 'Tool')
    {
        $required += @('NoSys.Net.dll', 'YKCat2.dll', 'NoSys.dll', 'YKCatN.dll', 'YKGroup.dll', 'YKMath2.dll', 'NoExt.dll', 'Runtime.dll')
    }
    if ($SelfContained)
    {
        $required += @('coreclr.dll', 'hostfxr.dll', 'PresentationFramework.dll')
    }
    foreach ($name in $required)
    {
        if (-not (Test-Path -LiteralPath (Join-Path $Destination $name) -PathType Leaf))
        {
            throw "生成结果不完整：$ProjectName 缺少 $name。"
        }
    }
}

$null = Get-Command dotnet -ErrorAction Stop
$dotnetVersion = (& dotnet --version)
if ($LASTEXITCODE -ne 0 -or [version]$dotnetVersion -lt [version]'10.0')
{
    throw '请先安装 .NET 10 SDK 或更新版本。'
}
$outputRoot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
# 每次使用新目录，不清理旧版本，不覆盖现有程序目录。
$buildRoot = Join-Path $outputRoot ((Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$null = New-Item -ItemType Directory -Path $buildRoot
$cache = Join-Path $buildRoot '.build'
$dependencyRoot = Join-Path $PSScriptRoot 'YK_Ethercat\Dlls\x64'
$transcribing = $false
try
{
    $null = Start-Transcript -Path (Join-Path $buildRoot 'build.log')
    $transcribing = $true
    Write-Host "输出目录：$buildRoot"
    Write-Host "模式：$Mode，SDK：$dotnetVersion，目标：win-x64"
    $nativeFiles = @('NoSys.Net.dll', 'YKCat2.dll', 'NoSys.dll', 'YKCatN.dll', 'YKGroup.dll', 'YKMath2.dll', 'NoExt.dll', 'Runtime.dll')
    $missing = @($nativeFiles | Where-Object { -not (Test-Path -LiteralPath (Join-Path $dependencyRoot $_) -PathType Leaf) })
    if ($missing.Count -gt 0)
    {
        Write-Host '优易控依赖不完整，使用已有脚本从 SDK 收集。'
        & (Join-Path $PSScriptRoot 'YK_Ethercat\Copy-YouKongDependencies.ps1') -SdkDirectory $SdkDirectory -Architecture x64 -DestinationDirectory $dependencyRoot
    }
    $projects = @('Main', 'Tool', 'YK_Ethercat.Tool')
    foreach ($project in $projects)
    {
        $projectPath = Join-Path $PSScriptRoot ($project + '\' + $project + '.csproj')
        $commonArguments = @($projectPath, '-r', 'win-x64', '--artifacts-path', $cache,
            '-p:PlatformTarget=x64', '-p:YouKongNativeArchitecture=x64', "-p:YouKongDependenciesDirectory=$dependencyRoot")
        if ($Mode -in @('All', 'Runtime'))
        {
            $destination = Join-Path (Join-Path $buildRoot 'Runtime') $project
            Invoke-DotNet (@('build') + $commonArguments + @('-c', 'Debug', '-p:SelfContained=false', '-o', $destination))
            Copy-InitialConfiguration $project $destination
            Assert-ProgramOutput $project $destination $false
        }
        if ($Mode -in @('All', 'Publish'))
        {
            $destination = Join-Path (Join-Path $buildRoot 'Publish') $project
            # WPF 及反射绑定保持多文件、不裁剪；发布目录包含 .NET，SDK 不需要安装到目标电脑。
            Invoke-DotNet (@('publish') + $commonArguments + @('-c', 'Release', '--self-contained', 'true',
                '-p:PublishSingleFile=false', '-p:PublishTrimmed=false', '-p:DebugSymbols=false', '-p:DebugType=None', '-o', $destination))
            Copy-InitialConfiguration $project $destination
            Assert-ProgramOutput $project $destination $true
        }
    }
    $instructions = @"
设备控制系统 Windows x64
生成时间：$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss zzz')
生成模式：$Mode
构建 SDK：$dotnetVersion
Runtime：Debug 运行版本，目标电脑需要 .NET 10 Windows Desktop Runtime x64。
Publish：Release 自包含版本，已包含 .NET 运行环境。
每个程序位于独立文件夹，请运行对应的 Main.exe、Tool.exe 或 YK_Ethercat.Tool.exe。
Config 使用源码中的初始 JSON，已有现场配置、Sqlite.db、日志均不打包。
缺失的其他默认配置和数据库由程序首次运行时按现有逻辑创建。部署后检查路径管理设置。
真机运行仍需安装优易控 Runtime、服务、驱动和授权；打包脚本不会注册服务或连接设备。
更新现场程序前请备份，保留现场 Config、Sqlite.db 和日志；不要直接用初始配置覆盖现场参数。
"@
    $instructions | Set-Content -LiteralPath (Join-Path $buildRoot '使用说明.txt') -Encoding UTF8
    if ($Mode -in @('All', 'Publish'))
    {
        $publishRoot = Join-Path $buildRoot 'Publish'
        $instructions | Set-Content -LiteralPath (Join-Path $publishRoot '使用说明.txt') -Encoding UTF8
        $archive = Join-Path $buildRoot 'AutomationControlSystem-win-x64.zip'
        Write-Host '正在生成发布 ZIP 包……'
        $entries = @(Get-ChildItem -LiteralPath $publishRoot | ForEach-Object { $_.FullName })
        Compress-Archive -LiteralPath $entries -DestinationPath $archive -CompressionLevel Fastest
        $hash = Get-FileHash -LiteralPath $archive -Algorithm SHA256
        ($hash.Hash + '  ' + [IO.Path]::GetFileName($archive)) | Set-Content -LiteralPath ($archive + '.sha256') -Encoding ASCII
    }
    '所有请求的版本均生成并完成文件完整性检查。' | Set-Content -LiteralPath (Join-Path $buildRoot 'BUILD-SUCCESS.txt') -Encoding UTF8
    Write-Host "生成成功：$buildRoot" -ForegroundColor Green
}
catch
{
    $_.Exception.Message | Set-Content -LiteralPath (Join-Path $buildRoot 'BUILD-FAILED.txt') -Encoding UTF8
    Write-Host "生成失败：$($_.Exception.Message)" -ForegroundColor Red
    throw
}
finally
{
    if ($transcribing)
    {
        $null = Stop-Transcript
    }
}
