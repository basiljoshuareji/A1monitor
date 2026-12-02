namespace A1.Monitor.Core.Settings;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The outcome of validating settings: valid, or a list of friendly messages.
/// </summary>
/// <remarks>
/// The messages are written in plain words because they can be shown to the
/// user unchanged.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class SettingsValidationResult
{
    private readonly List<string> _errors = new();

    /// <summary>The problems found; empty when the settings are valid.</summary>
    public IReadOnlyList<string> Errors => _errors;

    /// <summary>True when no problem was found.</summary>
    public bool IsValid => _errors.Count == 0;

    /// <summary>
    /// Adds one problem message.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="message">A short, friendly message.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    public void Add(string message)
    {
        _errors.Add(message);
    }
}
