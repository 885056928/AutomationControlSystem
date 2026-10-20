using YK_Ethercat.Controls.Core;
using YK_Ethercat.Tool.ViewModels;
using YKCat2;
using Hardware.Diagnostics;

namespace Tests;

/// <summary>错误说明直接来自 SDK 枚举，不连接控制器或加载原生 DLL。</summary>
public sealed class YkExceptionMessageTests
{
    [Theory]
    [InlineData(266, "库文件不匹配,从安装目录更新库文件(.h .dll)到应用程序")]
    [InlineData(265, "服务操作没有访问权限,请检查进程是否具备管理员权限。")]
    public void DefinedCode_IncludesNumericCodeOperationAndSdkDescription(int code, string description)
    {
        var error = new YkException("YKM_SysLoadLib", (YKE_RESULT_CODE)code);
        Assert.Contains("返回码 " + code, error.Message);
        Assert.Contains(description, error.Message);
        Assert.Contains(((YKE_RESULT_CODE)code).ToString(), error.Message);
        Assert.Equal("YKM_SysLoadLib", error.Operation);
        Assert.Equal((YKE_RESULT_CODE)code, error.ResultCode);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(int.MaxValue)]
    public void UndefinedCode_PreservesRawValueAndReportsUnknown(int code)
    {
        var error = new YkException("Read", (YKE_RESULT_CODE)code);
        Assert.Contains("返回码 " + code, error.Message);
        Assert.Contains("未知错误", error.Message);
        Assert.Equal((YKE_RESULT_CODE)code, error.ResultCode);
    }

    [Fact]
    public async Task ToolStatus_DisplaysCodeAndActualDescription()
    {
        var vm = new MainWindowViewModel(new MismatchedLibrarySession());
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            Assert.Contains("返回码 266", vm.StatusMessage);
            Assert.Contains("库文件不匹配,从安装目录更新库文件(.h .dll)到应用程序", vm.StatusMessage);
            Assert.False(vm.IsConnected);
            Assert.True(vm.IsEditable);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    private sealed class MismatchedLibrarySession : YkDiagnosticSession
    {
        public override void ConnectLocal()
        {
            throw new YkException("YKM_SysLoadLib", YKE_RESULT_CODE.YKE_RET_SYS_MISMATCH);
        }
    }
}
