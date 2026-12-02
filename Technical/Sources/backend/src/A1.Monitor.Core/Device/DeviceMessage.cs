namespace A1.Monitor.Core.Device;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Base type for everything the parser can return from one received line.
/// </summary>
/// <remarks>
/// Parsing never throws. A line that cannot be understood becomes an
/// InvalidMessage so the caller can log it and carry on (FR-ACQ-05).
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public abstract record DeviceMessage(string RawLine);

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// An acknowledgement of a set command: "ACK &lt;status code&gt;".
/// </summary>
/// <remarks>
/// Status codes: 0 success, 1 invalid argument, 2 invalid command, 3 command
/// cannot be processed in the current mode.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed record AckMessage(string RawLine, int StatusCode) : DeviceMessage(RawLine)
{
    /// <summary>True when the device accepted the command.</summary>
    public bool IsSuccess => StatusCode == 0;
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// An answer to a get command: "RSP &lt;fields&gt;".
/// </summary>
/// <remarks>
/// The fields are kept as text because their meaning depends on the
/// request. The protocol's TryGet methods turn them into typed values.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed record ResponseMessage(string RawLine, IReadOnlyList<string> Fields) : DeviceMessage(RawLine);

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Which state a device notification is about.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public enum NotificationSubject
{
    /// <summary>The pressure alarm flag (PRS).</summary>
    Pressure = 0,

    /// <summary>The temperature alarm flag (TMP).</summary>
    Temperature = 1,

    /// <summary>The system error flag (SYS_ERROR).</summary>
    SystemError = 2,
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// A message the device sends on its own: "NOTIFY &lt;PRS|TMP|SYS_ERROR&gt; &lt;0|1&gt;".
/// </summary>
/// <remarks>
/// Flag true means the condition started; false means it ended.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed record NotificationMessage(string RawLine, NotificationSubject Subject, bool Flag) : DeviceMessage(RawLine);

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// A line that is empty, malformed or not part of the protocol.
/// </summary>
/// <remarks>
/// Reason is a short English text for the log; it is not meant for the UI.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed record InvalidMessage(string RawLine, string Reason) : DeviceMessage(RawLine);
