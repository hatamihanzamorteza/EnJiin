using GameStudio.Application;
using GameStudio.SharedKernel;

namespace GameStudio.Api;

/// <summary>
/// Wraps the request pipeline and translates unhandled exceptions into HTTP
/// error responses: domain invariant violations become 400 responses, template
/// failures become 500 responses, client-aborted requests become a bodyless
/// 499 response and anything else becomes a generic 500 response whose detail
/// never leaks the underlying failure.
/// </summary>
internal sealed class ExceptionHandlingMiddleware
{
    private const int ClientClosedRequest = 499;

    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExceptionHandlingMiddleware"/> class.
    /// </summary>
    /// <param name="next">The next middleware of the pipeline.</param>
    /// <param name="logger">The middleware logger.</param>
    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Invokes the remaining pipeline and maps exceptions to error responses.
    /// Exceptions thrown after the response has started cannot be replaced and
    /// are left to the host.
    /// </summary>
    /// <param name="context">The HTTP context of the current request.</param>
    /// <returns>A task that completes when the response has been written.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception exception) when (!context.Response.HasStarted)
        {
            await HandleExceptionAsync(context, exception);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        switch (exception)
        {
            case DomainException domainException:
                _logger.LogDebug(
                    domainException,
                    "A domain invariant was violated while processing {Path}.",
                    context.Request.Path);

                await WriteProblemAsync(
                    context,
                    StatusCodes.Status400BadRequest,
                    "Domain rule violated",
                    domainException.Message);

                break;

            case TemplateException templateException:
                _logger.LogError(
                    templateException,
                    "A template failure occurred while processing {Path}.",
                    context.Request.Path);

                await WriteProblemAsync(
                    context,
                    StatusCodes.Status500InternalServerError,
                    "Template error",
                    templateException.Message);

                break;

            case OperationCanceledException:
                _logger.LogDebug(
                    exception,
                    "The client closed the request {Path} before it completed.",
                    context.Request.Path);

                context.Response.StatusCode = ClientClosedRequest;

                break;

            default:
                _logger.LogError(
                    exception,
                    "An unhandled exception occurred while processing {Path}.",
                    context.Request.Path);

                await WriteProblemAsync(
                    context,
                    StatusCodes.Status500InternalServerError,
                    "An unexpected error occurred",
                    detail: null);

                break;
        }
    }

    private static async Task WriteProblemAsync(HttpContext context, int statusCode, string title, string? detail)
    {
        // Executing an IResult writes the problem with the ambient JSON
        // options of the host, camelCase included.
        IResult problem = TypedResults.Problem(detail, statusCode: statusCode, title: title);
        await problem.ExecuteAsync(context);
    }
}
