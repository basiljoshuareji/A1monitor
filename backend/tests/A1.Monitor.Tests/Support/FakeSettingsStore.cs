using A1.Monitor.Core.Settings;

namespace A1.Monitor.Tests.Support;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// A settings store that keeps everything in memory, so service tests need no file.
/// </summary>
//////////////////////////////////////////////////////////////////////////
internal sealed class FakeSettingsStore : ISettingsStore
{
    private AppSettings? _saved;

    /// <summary>A warning to return from Load, to test the corrupt-file path.</summary>
    public string? Warning { get; set; }

    /// <summary>How many times Save was called.</summary>
    public int SaveCount { get; private set; }

    /// <summary>When true, Save throws an IOException.</summary>
    public bool FailOnSave { get; set; }

    /// <summary>The last settings that were saved, or null.</summary>
    public AppSettings? Saved => _saved?.Clone();

    /// <inheritdoc />
    public string FilePath => "memory://settings.json";

    /// <inheritdoc />
    public SettingsLoadResult Load()
    {
        return _saved is null
            ? new SettingsLoadResult(AppSettings.Default(), true, Warning)
            : new SettingsLoadResult(_saved.Clone(), false, null);
    }

    /// <inheritdoc />
    public void Save(AppSettings settings)
    {
        if (FailOnSave)
        {
            throw new IOException("Disk full (test).");
        }

        _saved = settings.Clone();
        SaveCount++;
    }

    /// <inheritdoc />
    public AppSettings Reset()
    {
        var defaults = AppSettings.Default();
        Save(defaults);
        return defaults;
    }
}
