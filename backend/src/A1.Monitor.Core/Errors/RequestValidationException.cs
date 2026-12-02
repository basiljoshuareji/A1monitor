namespace A1.Monitor.Core.Errors;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The user's input was refused by the backend's second check (NFR-REL-03).
/// </summary>
/// <remarks>
/// Carries a list of plain-word messages, one per problem. The API turns it
/// into a 400 answer with the messages, with no stack trace.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class RequestValidationException : Exception
{
    /// <summary>
    /// Creates the exception from a list of messages.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="errors">The friendly messages; at least one.</param>
    /// <Exceptions>
    /// ArgumentException when the list is null or empty.
    /// </Exceptions>
    public RequestValidationException(IReadOnlyList<string> errors)
        : base(errors is { Count: > 0 } ? string.Join(" ", errors) : throw new ArgumentException("At least one message is needed.", nameof(errors)))
    {
        Errors = errors;
    }

    /// <summary>
    /// Creates the exception from one message.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="error">The friendly message.</param>
    /// <Exceptions>None.</Exceptions>
    public RequestValidationException(string error)
        : this(new[] { error })
    {
    }

    /// <summary>The friendly messages.</summary>
    public IReadOnlyList<string> Errors { get; }
}
