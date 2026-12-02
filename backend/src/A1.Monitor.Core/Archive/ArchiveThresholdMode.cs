namespace A1.Monitor.Core.Archive;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Which limits colour the archive graph (FR-DAT-03, FR-DAT-04).
/// </summary>
//////////////////////////////////////////////////////////////////////////
public enum ArchiveThresholdMode
{
    /// <summary>Use the limits that were active when each sample was stored.</summary>
    Stored = 0,

    /// <summary>Use the limits that are set now.</summary>
    Current = 1,
}
