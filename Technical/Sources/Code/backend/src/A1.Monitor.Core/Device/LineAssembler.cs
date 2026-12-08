using System.Text;

namespace A1.Monitor.Core.Device;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Cuts a stream of received text into lines.
/// </summary>
/// <remarks>
/// The real simulator ends its replies with CR CR LF, the CLI document says
/// CR. A line ends at any CR or LF, and empty lines are skipped, so all of
/// these work. Text that has not reached its line end yet is kept until the
/// next chunk. A line that grows beyond MaxLineLength is dropped as garbage.
/// The class does no I/O and is not thread-safe; the caller locks.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class LineAssembler
{
    /// <summary>The longest line that is kept; longer text is treated as noise.</summary>
    public const int MaxLineLength = 1024;

    // calls return in chunks
    // chunk 1: "tempera"
    // chunk 2: "ture 23.5 C\r\r\nACK"
    // chunk 3: " 0\r\r\n"
    private readonly StringBuilder _pending = new();

    /// <summary>
    /// Adds received text and returns the lines that are now complete.
    /// </summary>
    /// <returns>Zero or more complete, non-empty lines without their terminators.</returns>
    /// <param name="chunk">The text that was just received; may hold part of a line or several lines.</param>
    /// <Exceptions>
    /// ArgumentNullException when chunk is null.
    /// </Exceptions>
    public IReadOnlyList<string> Append(string chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);

        var lines = new List<string>();
        foreach (var c in chunk)
        {
            if (c == '\r' || c == '\n')
            {
                if (_pending.Length > 0)
                {
                    lines.Add(_pending.ToString());
                    _pending.Clear();
                }

                continue;
            }

            if (_pending.Length >= MaxLineLength)
            {
                _pending.Clear();
            }

            _pending.Append(c);
        }

        return lines;
    }

    /// <summary>
    /// Forgets any incomplete line, for example after a reconnect.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    public void Reset()
    {
        _pending.Clear();
    }
}
