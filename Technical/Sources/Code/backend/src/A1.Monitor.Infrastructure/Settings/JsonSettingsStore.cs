using System.Text.Json;
using System.Text.Json.Serialization;
using A1.Monitor.Core.Settings;
using Serilog;

namespace A1.Monitor.Infrastructure.Settings;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Keeps the user settings in a JSON file (default: %APPDATA%\A1Monitor\settings.json).
/// </summary>
/// <remarks>
/// Writes are atomic: the new content goes to a temporary file first and
/// then replaces the real file, so a crash cannot leave a half-written file.
/// A missing file means a first run (defaults, no warning). A corrupt or
/// invalid file also gives the defaults, with a warning for the UI and a
/// log entry (FR-CFG-06). Property names are camelCase and enums are text,
/// so the file is easy to read.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class JsonSettingsStore : ISettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly ILogger _logger;
    private readonly object _lock = new();

    /// <summary>
    /// Creates a store for a settings file.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="filePath">The full path of the settings file.</param>
    /// <param name="logger">The Serilog logger.</param>
    /// <Exceptions>
    /// ArgumentException when the path is empty. ArgumentNullException when the logger is null.
    /// </Exceptions>
    public JsonSettingsStore(string filePath, ILogger logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(logger);

        FilePath = filePath;
        _logger = logger.ForContext<JsonSettingsStore>();
    }

    /// <inheritdoc />
    public string FilePath { get; }

    /// <summary>
    /// Gives the standard settings path for the current Windows user.
    /// </summary>
    /// <returns>The path %APPDATA%\A1Monitor\settings.json.</returns>
    /// <Exceptions>None.</Exceptions>
    public static string DefaultFilePath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "A1Monitor", "settings.json");
    }

    /// <inheritdoc />
    public SettingsLoadResult Load()
    {
        lock (_lock)
        {
            if (!File.Exists(FilePath))
            {
                _logger.Information("No settings file at {Path}; using the defaults.", FilePath);
                return new SettingsLoadResult(AppSettings.Default(), true, null);
            }

            try
            {
                var json = File.ReadAllText(FilePath);
                var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (settings is null)
                {
                    return UseDefaults("The settings file is empty.");
                }

                var check = SettingsValidator.Validate(settings);
                if (!check.IsValid)
                {
                    return UseDefaults("The settings file holds invalid values: " + string.Join(" ", check.Errors));
                }

                _logger.Information("Settings loaded from {Path}.", FilePath);
                return new SettingsLoadResult(settings, false, null);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                _logger.Warning(ex, "The settings file {Path} could not be read.", FilePath);
                return new SettingsLoadResult(AppSettings.Default(), true, DefaultWarning);
            }
        }
    }

    /// <inheritdoc />
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        lock (_lock)
        {
            var directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(settings, JsonOptions));
                if (File.Exists(FilePath))
                {
                    File.Replace(temp, FilePath, null);
                }
                else
                {
                    File.Move(temp, FilePath);
                }

                _logger.Debug("Settings saved to {Path}.", FilePath);
            }
            finally
            {
                if (File.Exists(temp))
                {
                    File.Delete(temp);
                }
            }
        }
    }

    /// <inheritdoc />
    public AppSettings Reset()
    {
        var defaults = AppSettings.Default();
        Save(defaults);
        _logger.Information("Settings reset to the defaults.");
        return defaults;
    }

    private const string DefaultWarning = "The settings file could not be read, so the default settings are used.";

    /// <summary>
    /// Gives the built-in defaults for a settings file that cannot be used, and logs why.
    /// </summary>
    /// <returns>A load result with the defaults and the standard warning for the user.</returns>
    /// <param name="reason">Why the file was not used, for the log.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    /// <remarks>
    /// The file is not changed. The caller holds the lock.
    /// </remarks>
    private SettingsLoadResult UseDefaults(string reason)
    {
        _logger.Warning("{Reason} Using the defaults.", reason);
        return new SettingsLoadResult(AppSettings.Default(), true, DefaultWarning);
    }
}
