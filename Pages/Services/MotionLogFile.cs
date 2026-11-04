using System.IO;
using System.Text;
using Language.Services;
using Microsoft.Win32;

namespace Pages.Services;

internal static class MotionLogFile
{
    /// <summary>选定路径后固定当前窗口的记录，以带 BOM 的 UTF-8 文本保存。取消时返回空路径。</summary>
    public static async Task<string?> ExportAsync(string? path, string filePrefix, IEnumerable<string> entries)
    {
        if (path is null)
        {
            var dialog = new SaveFileDialog
            {
                Title = LanguageManager.GetString("Motion_LogExport"),
                Filter = "Text (*.txt)|*.txt",
                FileName = $"{filePrefix}_{DateTime.Now:yyyyMMdd_HHmmss}.txt",
                DefaultExt = ".txt",
                AddExtension = true
            };
            if (dialog.ShowDialog() != true) return null;
            path = dialog.FileName;
        }

        var visible = entries.ToArray();
        await File.WriteAllLinesAsync(path, visible, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return path;
    }
}
