namespace A1.Monitor.Core.Device;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Base type for everything that can go wrong while talking to the device.
/// </summary>
/// <remarks>
/// The message is written in plain words and is safe to show to the user.
/// Technical detail goes to the log, not into the message.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public class DeviceException : Exception
{
    /// <summary>
    /// Creates the exception.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="message">A friendly message for the user.</param>
    /// <param name="innerException">The technical cause, if there is one.</param>
    /// <Exceptions>None.</Exceptions>
    public DeviceException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// A command was needed while no connection is open.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public sealed class DeviceNotConnectedException : DeviceException
{
    /// <summary>Creates the exception with the standard message.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    public DeviceNotConnectedException()
        : base("The device is not connected. Please connect first.")
    {
    }
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The device did not answer a command within the time limit.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public sealed class DeviceTimeoutException : DeviceException
{
    /// <summary>
    /// Creates the exception.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="command">The command that got no answer (for the log).</param>
    /// <Exceptions>None.</Exceptions>
    public DeviceTimeoutException(string command)
        : base("The device did not answer in time. Please check the cable and the connection settings.")
    {
        Command = command;
    }

    /// <summary>The command that got no answer.</summary>
    public string Command { get; }
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The device answered a set command with an ACK code other than 0.
/// </summary>
/// <remarks>
/// Codes: 1 invalid argument, 2 invalid command, 3 command cannot be
/// processed in the current mode.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class DeviceRejectedException : DeviceException
{
    /// <summary>
    /// Creates the exception.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="statusCode">The ACK status code.</param>
    /// <Exceptions>None.</Exceptions>
    public DeviceRejectedException(int statusCode)
        : base(MessageFor(statusCode))
    {
        StatusCode = statusCode;
    }

    /// <summary>The ACK status code that the device sent.</summary>
    public int StatusCode { get; }

    /// <summary>
    /// Chooses the friendly message for an ACK status code.
    /// </summary>
    /// <returns>The message for the user; a general refusal text for an unknown code.</returns>
    /// <param name="statusCode">The ACK status code from the device.</param>
    /// <Exceptions>None.</Exceptions>
    private static string MessageFor(int statusCode)
    {
        return statusCode switch
        {
            1 => "The device did not accept the value.",
            2 => "The device did not understand the command.",
            3 => "That is not possible in the current mode of the device.",
            _ => "The device refused the command.",
        };
    }
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The device sent a reply that the software cannot understand.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public sealed class DeviceProtocolException : DeviceException
{
    /// <summary>
    /// Creates the exception.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="command">The command that was sent (for the log).</param>
    /// <param name="reply">The reply that was received (for the log).</param>
    /// <Exceptions>None.</Exceptions>
    public DeviceProtocolException(string command, string reply)
        : base("The device sent a reply that the software does not understand.")
    {
        Command = command;
        Reply = reply;
    }

    /// <summary>The command that was sent.</summary>
    public string Command { get; }

    /// <summary>The reply that was received.</summary>
    public string Reply { get; }
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The device sent a reading in a unit that the software does not accept.
/// </summary>
/// <remarks>
/// The software asks for every reading in C or mbar, so this means the
/// device ignored the unit in the command. The device is alive, so this is
/// not counted as "not answering".
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class DeviceUnitException : DeviceException
{
    /// <summary>
    /// Creates the exception.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="quantity">What was read, such as "temperature" or "pressure".</param>
    /// <param name="receivedUnit">The unit the device sent.</param>
    /// <param name="expectedUnit">The unit the software accepts.</param>
    /// <param name="command">The command that was sent (for the log).</param>
    /// <param name="reply">The reply that was received (for the log).</param>
    /// <Exceptions>None.</Exceptions>
    public DeviceUnitException(string quantity, string receivedUnit, string expectedUnit, string command, string reply)
        : base($"The device sent the {quantity} in {receivedUnit}, but the software accepts only {expectedUnit}. "
            + $"Please set the {quantity} unit of the device to {expectedUnit}.")
    {
        Quantity = quantity;
        ReceivedUnit = receivedUnit;
        ExpectedUnit = expectedUnit;
        Command = command;
        Reply = reply;
    }

    /// <summary>What was read, such as "temperature" or "pressure".</summary>
    public string Quantity { get; }

    /// <summary>The unit the device sent.</summary>
    public string ReceivedUnit { get; }

    /// <summary>The unit the software accepts.</summary>
    public string ExpectedUnit { get; }

    /// <summary>The command that was sent.</summary>
    public string Command { get; }

    /// <summary>The reply that was received.</summary>
    public string Reply { get; }
}
