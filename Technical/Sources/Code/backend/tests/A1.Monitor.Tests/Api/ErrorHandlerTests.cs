using System.Data.Common;
using System.Text.Json;
using A1.Monitor.Api.Errors;
using A1.Monitor.Core.Device;
using A1.Monitor.Core.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace A1.Monitor.Tests.Api;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests that every kind of exception becomes a short, friendly problem-details answer with no
/// stack trace and no technical text (NFR-REL-01).
/// </summary>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class ErrorHandlerTests
{
    private readonly GlobalExceptionHandler _handler = new(new LoggerConfiguration().CreateLogger());

    /// <summary>
    /// Makes an HTTP context with an empty services list and a memory stream for the response body.
    /// </summary>
    /// <returns>The new context.</returns>
    /// <Exceptions>None.</Exceptions>
    private static DefaultHttpContext CreateContext()
    {
        return new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().BuildServiceProvider(),
            Response = { Body = new MemoryStream() },
        };
    }

    /// <summary>
    /// Gives an exception to the error handler and reads the problem-details answer it wrote.
    /// </summary>
    /// <returns>The status code and the JSON body that the handler wrote.</returns>
    /// <param name="exception">The exception to handle.</param>
    /// <Exceptions>AssertFailedException when the handler does not handle the exception or the content type is wrong.</Exceptions>
    private async Task<(int Status, JsonElement Body)> Handle(Exception exception)
    {
        var context = CreateContext();

        var handled = await _handler.TryHandleAsync(context, exception, CancellationToken.None);

        Assert.IsTrue(handled);
        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.AreEqual("application/problem+json", context.Response.ContentType);
        return (context.Response.StatusCode, document.RootElement.Clone());
    }

    /// <summary>The messages from invalid input are passed on, with a list of errors, as 400.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task ValidationErrors_Are400WithTheMessages()
    {
        var (status, body) = await Handle(new RequestValidationException(new[] { "First problem.", "Second problem." }));

        Assert.AreEqual(400, status);
        Assert.AreEqual("The request is not valid.", body.GetProperty("title").GetString());
        Assert.AreEqual("First problem. Second problem.", body.GetProperty("detail").GetString());
        Assert.AreEqual(2, body.GetProperty("errors").GetArrayLength());
    }

    /// <summary>Device problems map to the right status, with the friendly message unchanged.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task DeviceProblems_MapToTheRightStatus()
    {
        var (notConnected, _) = await Handle(new DeviceNotConnectedException());
        var (rejected, rejectedBody) = await Handle(new DeviceRejectedException(3));
        var (generic, _) = await Handle(new DeviceException("The device could not be connected."));
        var (timeout, timeoutBody) = await Handle(new DeviceTimeoutException("get mode"));
        var (protocol, protocolBody) = await Handle(new DeviceProtocolException("get mode", "@@"));

        Assert.AreEqual(409, notConnected);
        Assert.AreEqual(409, rejected);
        Assert.AreEqual("That is not possible in the current mode of the device.", rejectedBody.GetProperty("detail").GetString());
        Assert.AreEqual(409, generic);
        Assert.AreEqual(504, timeout);
        StringAssert.Contains(timeoutBody.GetProperty("detail").GetString()!, "did not answer");
        Assert.AreEqual(502, protocol);
        Assert.IsFalse(protocolBody.GetRawText().Contains("@@", StringComparison.Ordinal), "The raw reply is for the log, not for the user.");
        Assert.IsFalse(timeoutBody.GetRawText().Contains("get mode", StringComparison.Ordinal), "The command is for the log, not for the user.");
    }

    /// <summary>A database that is down is a 503 with a plain message, whichever way it shows up.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task ADatabaseThatIsDown_Is503()
    {
        var (fromDb, body) = await Handle(new FakeDbException("Login failed for user 'sa' on server SECRETSERVER"));
        var (fromUpdate, _) = await Handle(new DbUpdateException("Save failed on SECRETSERVER."));
        var (wrapped, _) = await Handle(new InvalidOperationException("outer", new FakeDbException("inner")));

        Assert.AreEqual(503, fromDb);
        Assert.AreEqual(503, fromUpdate);
        Assert.AreEqual(503, wrapped);
        Assert.IsFalse(body.GetRawText().Contains("SECRETSERVER", StringComparison.Ordinal));
        StringAssert.Contains(body.GetProperty("detail").GetString()!, "Live monitoring continues");
    }

    /// <summary>A settings file that cannot be written gives a plain message.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task ASettingsFileThatCannotBeWritten_Is500WithAPlainMessage()
    {
        var (status, body) = await Handle(new IOException(@"The process cannot access the file 'C:\Users\someone\secret.json'."));

        Assert.AreEqual(500, status);
        Assert.AreEqual("The settings could not be saved.", body.GetProperty("title").GetString());
        Assert.IsFalse(body.GetRawText().Contains("secret", StringComparison.Ordinal));
    }

    /// <summary>An unknown error never leaks its message or stack trace.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task AnUnknownError_LeaksNothing()
    {
        var (status, body) = await Handle(new InvalidOperationException(@"Connection string Server=SECRETSERVER;Password=hunter2 at C:\src\Program.cs"));

        Assert.AreEqual(500, status);
        Assert.AreEqual("Something went wrong.", body.GetProperty("title").GetString());
        var text = body.GetRawText();
        foreach (var forbidden in new[] { "SECRETSERVER", "hunter2", "Program.cs", "InvalidOperationException", "   at " })
        {
            Assert.IsFalse(text.Contains(forbidden, StringComparison.Ordinal), forbidden);
        }
    }

    /// <summary>When the browser has gone away, nothing is written.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task ACancelledRequest_WritesNothing()
    {
        using var aborted = new CancellationTokenSource();
        var context = CreateContext();
        context.RequestAborted = aborted.Token;
        aborted.Cancel();

        var handled = await _handler.TryHandleAsync(context, new OperationCanceledException(), CancellationToken.None);

        Assert.IsTrue(handled);
        Assert.AreEqual(0, context.Response.Body.Length);
    }

    //////////////////////////////////////////////////////////////////////////
    /// <summary>
    /// A database exception that a test can create, because DbException cannot be created directly.
    /// </summary>
    //////////////////////////////////////////////////////////////////////////
    private sealed class FakeDbException : DbException
    {
        /// <summary>
        /// Creates the exception with a message.
        /// </summary>
        /// <returns>Nothing.</returns>
        /// <param name="message">The text of the exception.</param>
        /// <Exceptions>None.</Exceptions>
        public FakeDbException(string message)
            : base(message)
        {
        }
    }
}
