using Tottepeta.Core.Diagnostics;

namespace Tottepeta.Core.Tests.Diagnostics;

public class LogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "Tottepeta.Tests." + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Error_AppendsMessageAndException_AndRotatesWhenLarge()
    {
        string path = Path.Combine(_dir, "logs", "tottepeta.log");
        Log.Initialize(path);

        Log.Error("書き出しに失敗", new InvalidOperationException("boom"));
        var text = File.ReadAllText(path);
        Assert.Contains("ERROR", text);
        Assert.Contains("書き出しに失敗", text);
        Assert.Contains("boom", text);

        File.AppendAllText(path, new string('x', (int)Log.MaxBytes));
        Log.Info("次の行");
        Assert.True(File.Exists(path + ".old"));
        Assert.Contains("次の行", File.ReadAllText(path));
        Assert.True(new FileInfo(path).Length < Log.MaxBytes);
    }

    public void Dispose()
    {
        Log.Initialize(null);
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }
}
