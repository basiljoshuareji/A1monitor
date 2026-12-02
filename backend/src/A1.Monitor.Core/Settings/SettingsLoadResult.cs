namespace A1.Monitor.Core.Settings;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The result of loading the settings file.
/// </summary>
/// <remarks>
/// A missing or corrupt file never throws. The store returns the defaults
/// and a warning that the UI can show (FR-CFG-06). A first run with no file
/// is normal, so it has UsedDefaults set but no warning.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed record SettingsLoadResult(AppSettings Settings, bool UsedDefaults, string? Warning);
