using System.Collections;
using System.Windows;

namespace Tests;

public sealed class LanguageTests
{
    [Fact]
    public async Task LanguageDictionaries_ContainParallelKeys()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var chinese = LoadDictionary("Strings.zh-CN.xaml");
            var english = LoadDictionary("Strings.en-US.xaml");

            Assert.Equal(chinese.Count, english.Count);
            Assert.NotEqual(chinese["Login_Title"], english["Login_Title"]);

            foreach (DictionaryEntry entry in chinese)
            {
                Assert.True(english.Contains(entry.Key), $"Missing English resource: {entry.Key}");
            }
        });
    }

    private static ResourceDictionary LoadDictionary(string fileName)
    {
        return (ResourceDictionary)Application.LoadComponent(
            new Uri($"/Language;component/Resources/{fileName}", UriKind.Relative));
    }
}
