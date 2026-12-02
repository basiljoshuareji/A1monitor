namespace A1.Monitor.Core.Live;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// How serious a message to the user is.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public enum NoticeLevel
{
    /// <summary>Good to know, nothing is wrong.</summary>
    Info = 0,

    /// <summary>Something is wrong but monitoring continues (for example the database is down).</summary>
    Warning = 1,

    /// <summary>An action failed.</summary>
    Error = 2,
}
