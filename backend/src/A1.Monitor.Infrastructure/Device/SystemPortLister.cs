using System.IO.Ports;
using System.Text.RegularExpressions;
using A1.Monitor.Core.Device;

namespace A1.Monitor.Infrastructure.Device;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Lists the serial ports of this PC through System.IO.Ports.
/// </summary>
/// <remarks>
/// Names are sorted in natural order, so COM2 comes before COM10.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed partial class SystemPortLister : IPortLister
{
    /// <inheritdoc />
    public IReadOnlyList<string> GetPortNames() => SortNaturally(SerialPort.GetPortNames());

    /// <summary>
    /// Removes duplicates and sorts port names by their number, so COM2 comes before COM10.
    /// </summary>
    /// <returns>The sorted, distinct names.</returns>
    /// <param name="names">The port names as the system reports them.</param>
    /// <Exceptions>
    /// ArgumentNullException when names is null.
    /// </Exceptions>
    public static IReadOnlyList<string> SortNaturally(IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);

        return names
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(NumberOf)
            .ThenBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    [GeneratedRegex(@"(\d+)$")]
    private static partial Regex TrailingNumber();

    private static int NumberOf(string name)
    {
        var match = TrailingNumber().Match(name);
        return match.Success && int.TryParse(match.Value, out var number) ? number : int.MaxValue;
    }
}
