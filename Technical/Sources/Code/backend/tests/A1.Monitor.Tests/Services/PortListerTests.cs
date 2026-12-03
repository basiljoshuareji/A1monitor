using A1.Monitor.Infrastructure.Device;

namespace A1.Monitor.Tests.Services;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the order of the port list that the user sees (FR-CONN-01).
/// </summary>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class PortListerTests
{
    /// <summary>Ports are sorted by number, so COM2 comes before COM10, and duplicates are removed.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Ports_AreSortedNaturally()
    {
        var sorted = SystemPortLister.SortNaturally(new[] { "COM10", "COM2", "COM15", "COM1", "com2", "COM14" });

        CollectionAssert.AreEqual(new[] { "COM1", "COM2", "COM10", "COM14", "COM15" }, sorted.ToArray());
    }

    /// <summary>Names without a number go last, in alphabetical order.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void NamesWithoutANumber_GoLast()
    {
        var sorted = SystemPortLister.SortNaturally(new[] { "ttyUSB", "COM3", "ACM" });

        CollectionAssert.AreEqual(new[] { "COM3", "ACM", "ttyUSB" }, sorted.ToArray());
    }

    /// <summary>An empty list stays empty, and a null list is refused.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void EmptyAndNull()
    {
        Assert.IsEmpty(SystemPortLister.SortNaturally(Array.Empty<string>()));
        Assert.ThrowsExactly<ArgumentNullException>(() => SystemPortLister.SortNaturally(null!));
    }
}
