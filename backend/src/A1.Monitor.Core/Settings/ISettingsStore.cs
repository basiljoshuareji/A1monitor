namespace A1.Monitor.Core.Settings;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Loads and saves the user settings.
/// </summary>
/// <remarks>
/// Keeps file access behind an interface so services can be tested with a
/// fake store. The real implementation writes settings.json.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public interface ISettingsStore
{
    /// <summary>The full path of the settings file.</summary>
    string FilePath { get; }

    /// <summary>
    /// Loads the settings.
    /// </summary>
    /// <returns>The settings; defaults plus a warning when the file is missing or corrupt.</returns>
    /// <Exceptions>
    /// None for a missing or corrupt file. Unexpected I/O errors are reported as a warning.
    /// </Exceptions>
    SettingsLoadResult Load();

    /// <summary>
    /// Saves the settings.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="settings">The settings to save.</param>
    /// <Exceptions>
    /// ArgumentNullException when settings is null. IOException when the file cannot be written.
    /// </Exceptions>
    void Save(AppSettings settings);

    /// <summary>
    /// Writes the built-in defaults to the file and returns them.
    /// </summary>
    /// <returns>A fresh default settings object.</returns>
    /// <Exceptions>
    /// IOException when the file cannot be written.
    /// </Exceptions>
    AppSettings Reset();
}
