using A1.Monitor.Core.Device;

namespace A1.Monitor.Tests.Core;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for cutting received serial text into lines, including the simulator's CR CR LF.
/// </summary>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class LineAssemblerTests
{
    private readonly LineAssembler _assembler = new();

    /// <summary>Any mix of CR and LF ends a line, and empty lines are skipped.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="text">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow("RSP 25.00 C\r\r\n")]
    [DataRow("RSP 25.00 C\r")]
    [DataRow("RSP 25.00 C\n")]
    [DataRow("RSP 25.00 C\r\n")]
    [DataRow("\r\nRSP 25.00 C\r\r\n\r\n")]
    public void LineEndings_AreAllUnderstood(string text)
    {
        var lines = _assembler.Append(text);

        CollectionAssert.AreEqual(new[] { "RSP 25.00 C" }, lines.ToArray());
    }

    /// <summary>Several lines in one chunk come out in order.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void SeveralLines_InOneChunk()
    {
        var lines = _assembler.Append("ACK 0\r\r\nRSP RUNTIME\r\r\nACK 3\r\r\n");

        CollectionAssert.AreEqual(new[] { "ACK 0", "RSP RUNTIME", "ACK 3" }, lines.ToArray());
    }

    /// <summary>A line split across chunks is joined, and nothing comes out until it is complete.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void ALineSplitAcrossChunks_IsJoined()
    {
        Assert.IsEmpty(_assembler.Append("RSP 26."));
        Assert.IsEmpty(_assembler.Append("55 "));
        var lines = _assembler.Append("C\r\r");

        CollectionAssert.AreEqual(new[] { "RSP 26.55 C" }, lines.ToArray());
        Assert.IsEmpty(_assembler.Append("\n"));
    }

    /// <summary>An empty chunk or only line ends give nothing.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void EmptyInput_GivesNothing()
    {
        Assert.IsEmpty(_assembler.Append(string.Empty));
        Assert.IsEmpty(_assembler.Append("\r\n\r\r\n"));
    }

    /// <summary>Reset forgets an incomplete line.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Reset_ForgetsAnIncompleteLine()
    {
        _assembler.Append("RSP 25.0");
        _assembler.Reset();

        CollectionAssert.AreEqual(new[] { "ACK 0" }, _assembler.Append("ACK 0\r").ToArray());
    }

    /// <summary>Endless text with no line end cannot grow without limit.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void ARunawayLine_IsDropped()
    {
        _assembler.Append(new string('x', LineAssembler.MaxLineLength * 3));

        var lines = _assembler.Append("\r");

        Assert.HasCount(1, lines);
        Assert.IsLessThanOrEqualTo(LineAssembler.MaxLineLength, lines[0].Length);
    }

    /// <summary>A null chunk is a programming error.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void NullChunk_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => _assembler.Append(null!));
    }
}
