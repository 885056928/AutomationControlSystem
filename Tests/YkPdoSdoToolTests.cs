using YK_Ethercat.Tool.ViewModels;
using Hardware.Diagnostics;
using System.Text.Json;

namespace Tests;

public sealed class YkPdoSdoToolTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pdo_ReadAndWriteUseTypedAddressesAndWordArrays(bool objectMode)
    {
        var session = new FakeSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            Assert.False(vm.PdoSdoPage.ReadPdoCommand.CanExecute(null));
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.PdoSdoPage;
            page.PdoAddressMode = objectMode ? "对象索引" : "G 索引";
            page.SlaveIndex = "0x2";
            page.PdoGIndex = "0x10";
            page.PdoWordCount = "2";
            page.PdoData = "1, 0xffff";
            await page.ReadPdoCommand.ExecuteAsync(null);
            Assert.Equal(objectMode ? "Pdo.ReadObject" : "Pdo.ReadIndex", session.Key);
            using (var json = JsonDocument.Parse(session.Json))
            {
                Assert.Equal(2u, json.RootElement.GetProperty("slaveIndex").GetUInt32());
                Assert.Equal(objectMode ? 0x6040u : 16u, json.RootElement.GetProperty(objectMode ? "index" : "gIndex").GetUInt32());
                Assert.Equal(2, json.RootElement.GetProperty("wordCount").GetInt32());
            }
            Assert.Contains("0xFFFF", page.PdoResult);
            await page.WritePdoCommand.ExecuteAsync(null);
            Assert.Equal(objectMode ? "Pdo.WriteObject" : "Pdo.WriteIndex", session.Key);
            using var write = JsonDocument.Parse(session.Json);
            Assert.Equal(new[] { 1, 65535 }, write.RootElement.GetProperty("data").EnumerateArray().Select(item => item.GetInt32()));
            Assert.False(write.RootElement.TryGetProperty("wordCount", out _));
            Assert.False(vm.IsConfirmationPending);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("4097")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("4294967296")]
    public async Task InvalidLengthsAndOverflowDisableRead(string value)
    {
        var vm = new MainWindowViewModel(new FakeSession());
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            vm.PdoSdoPage.PdoWordCount = value;
            Assert.False(vm.PdoSdoPage.ReadPdoCommand.CanExecute(null));
            vm.PdoSdoPage.PdoData = "65536";
            Assert.False(vm.PdoSdoPage.WritePdoCommand.CanExecute(null));
            vm.PdoSdoPage.SdoByteCount = "1";
            vm.PdoSdoPage.SdoValue = "256";
            Assert.False(vm.PdoSdoPage.WriteSdoCommand.CanExecute(null));
            vm.PdoSdoPage.SdoIndex = "65536";
            Assert.False(vm.PdoSdoPage.ReadSdoCommand.CanExecute(null));
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Sdo_TracksZeroQueueAndOnlyDisplaysValidCompletedData()
    {
        var session = new FakeSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.PdoSdoPage;
            await page.ReadSdoCommand.ExecuteAsync(null);
            Assert.Contains("队列 0", page.SdoQueueInfo);
            Assert.Contains("尚未确认完成", page.SdoResult);
            Assert.True(page.QuerySdoCommand.CanExecute(null));
            await page.QuerySdoCommand.ExecuteAsync(null);
            Assert.Contains("尚未完成", page.SdoResult);
            Assert.DoesNotContain("1234", page.SdoResult);
            session.Completed = true;
            await page.QuerySdoCommand.ExecuteAsync(null);
            Assert.Contains("1234", page.SdoResult);
            page.SdoByteCount = "2";
            page.SdoValue = "0xffff";
            await page.WriteSdoCommand.ExecuteAsync(null);
            Assert.Equal("Sdo.BeginWrite", session.Key);
            await page.QuerySdoCommand.ExecuteAsync(null);
            Assert.Contains("未进行对象回读验证", page.SdoResult);
            Assert.DoesNotContain("1234", page.SdoResult);
            page.Master = "YKE_ECAT_B";
            Assert.False(page.QuerySdoCommand.CanExecute(null));
            await page.ReadSdoCommand.ExecuteAsync(null);
            page.SlaveIndex = "1";
            Assert.False(page.QuerySdoCommand.CanExecute(null));
            await page.ReadSdoCommand.ExecuteAsync(null);
            await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            Assert.False(page.QuerySdoCommand.CanExecute(null));
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Reset_InvalidatesQueueOnlyAfterConfirmationAndErrorsRemainVisible()
    {
        var session = new FakeSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.PdoSdoPage;
            await page.ReadSdoCommand.ExecuteAsync(null);
            await vm.SystemPage.WarmResetCommand.ExecuteAsync(null);
            vm.CancelCommand.Execute(null);
            Assert.True(page.QuerySdoCommand.CanExecute(null));
            await vm.SystemPage.WarmResetCommand.ExecuteAsync(null);
            await vm.ConfirmCommand.ExecuteAsync(null);
            Assert.False(page.QuerySdoCommand.CanExecute(null));
            session.Fail = true;
            await page.WritePdoCommand.ExecuteAsync(null);
            Assert.Contains("失败", page.PdoResult);
            Assert.Contains("266：库文件不匹配", vm.StatusMessage);
            Assert.Equal(1, session.WriteAttempts);
            session.Fail = false;
            page.PdoWordCount = "1";
            await page.ReadPdoCommand.ExecuteAsync(null);
            Assert.Contains("失败", page.PdoResult);
            Assert.Contains("字数与请求不一致", vm.StatusMessage);
            page.SlaveIndex = "invalid";
            Assert.True(page.ReadIdleCountCommand.CanExecute(null));
            await page.ReadIdleCountCommand.ExecuteAsync(null);
            Assert.Equal("8", page.IdleCount);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    internal sealed class FakeSession : YkDiagnosticSession
    {
        private bool _connected;
        public bool Completed, Fail;
        public int WriteAttempts;
        public string Key = "", Json = "";
        public override bool IsConnected => _connected;
        public override bool IsControllerConnected => _connected;
        public override void ConnectLocal() => _connected = true;
        public override void Disconnect() => _connected = false;
        public override void Dispose() => _connected = false;
        public override string Execute(string key, string json)
        {
            Key = key;
            Json = json;
            if (key.StartsWith("Pdo.Write", StringComparison.Ordinal)) WriteAttempts++;
            if (Fail) throw new InvalidOperationException("266：库文件不匹配");
            return key switch
            {
                "Pdo.ReadIndex" or "Pdo.ReadObject" => "[1,65535]",
                "Sdo.BeginRead" or "Sdo.BeginWrite" => "0",
                "Sdo.ReadStatus" => "{\"valid\":\"" + (Completed ? "YKE_TRUE" : "YKE_FALSE") + "\",\"data\":1234,\"tim\":2.5}",
                "Sdo.GetIdleCount" => "8",
                _ => "SDK 已接受指令。"
            };
        }
    }
    [Fact]
    public async Task Menu_ContainsDedicatedPdoSdoPage()
    {
        var vm = new MainWindowViewModel(new YkDiagnosticToolTests.FakeSession());
        try
        {
            Assert.Contains(vm.Menus, menu => menu.Title == "PDO/SDO" && menu.PageTemplateKey == "PdoSdoPage");
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }
}
