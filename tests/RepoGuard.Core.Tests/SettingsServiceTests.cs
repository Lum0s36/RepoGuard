using RepoGuard.Core.Settings;

namespace RepoGuard.Core.Tests;

public class SettingsServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "repoguard-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }

    [Fact]
    public void Save_then_load_roundtrips_values()
    {
        var first = new SettingsService(_dir);
        first.Current.SourcesFolder = @"D:\src";
        first.Current.VerboseLogging = false;
        first.Save();

        var second = new SettingsService(_dir);

        Assert.Equal(@"D:\src", second.Current.SourcesFolder);
        Assert.False(second.Current.VerboseLogging);
    }

    [Fact]
    public void Corrupt_file_falls_back_to_defaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "{ not json");

        var service = new SettingsService(_dir);

        Assert.True(service.Current.VerboseLogging);
    }

    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void Token_roundtrips_and_is_not_stored_in_plain_text()
    {
        var protectedToken = TokenProtector.Protect("ghp_secret");

        Assert.DoesNotContain("ghp_secret", protectedToken);
        Assert.Equal("ghp_secret", TokenProtector.Unprotect(protectedToken));
        Assert.Equal("", TokenProtector.Unprotect("garbage"));
    }
}
