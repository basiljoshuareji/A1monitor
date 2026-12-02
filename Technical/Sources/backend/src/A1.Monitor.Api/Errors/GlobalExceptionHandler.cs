using System.Data.Common;
using A1.Monitor.Core.Device;
using A1.Monitor.Core.Errors;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ILogger = Serilog.ILogger;

namespace A1.Monitor.Api.Errors;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Turns every unhandled exception into a short, friendly problem-details answer.
/// </summary>
/// <remarks>
/// The answer never holds a stack trace or an exception message of an unknown
/// error; the full exception goes to the log (NFR-REL-01). Mapping: invalid input
/// 400, device state problems 409, a device that does not answer 504, a reply that
/// makes no sense 502, a database that is down 503, anything else 500. Friendly
/// messages from the services are passed on unchanged.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger _logger;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="logger">The Serilog logger.</param>
    /// <Exceptions>
    /// ArgumentNullException when the logger is null.
    /// </Exceptions>
    public GlobalExceptionHandler(ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger.ForContext<GlobalExceptionHandler>();
    }

    /// <summary>
    /// Writes the problem-details answer for an exception.
    /// </summary>
    /// <returns>True when the answer was written.</returns>
    /// <param name="httpContext">The request.</param>
    /// <param name="exception">The exception that was thrown.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            return true;
        }

        var problem = Map(exception);
        if (problem.Status >= 500 && exception is not DeviceException)
        {
            _logger.Error(exception, "An unhandled error in {Method} {Path}.", httpContext.Request.Method, httpContext.Request.Path);
        }
        else
        {
            _logger.Warning("{Method} {Path} failed with {Status}: {Message}", httpContext.Request.Method, httpContext.Request.Path, problem.Status, problem.Detail);
        }

        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        await httpContext.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", cancellationToken);
        return true;
    }

    private static ProblemDetails Map(Exception exception)
    {
        switch (exception)
        {
            case RequestValidationException validation:
                var problem = Create(StatusCodes.Status400BadRequest, "The request is not valid.", validation.Message);
                problem.Extensions["errors"] = validation.Errors;
                return problem;

            case DeviceTimeoutException timeout:
                return Create(StatusCodes.Status504GatewayTimeout, "The device did not answer.", timeout.Message);

            case DeviceProtocolException protocol:
                return Create(StatusCodes.Status502BadGateway, "The device reply was not understood.", protocol.Message);

            case DeviceException device:
                return Create(StatusCodes.Status409Conflict, "The device cannot do that now.", device.Message);

            case DbException or DbUpdateException:
            case InvalidOperationException { InnerException: DbException }:
                return Create(StatusCodes.Status503ServiceUnavailable, "The database is not available.", "The database could not be reached. Live monitoring continues, but stored data cannot be read or saved now.");

            case IOException:
                return Create(StatusCodes.Status500InternalServerError, "The settings could not be saved.", "The settings file could not be written. Please check that the folder is writable.");

            default:
                return Create(StatusCodes.Status500InternalServerError, "Something went wrong.", "An unexpected error happened. The details are in the log file.");
        }
    }

    private static ProblemDetails Create(int status, string title, string detail)
    {
        return new ProblemDetails { Status = status, Title = title, Detail = detail };
    }
}
