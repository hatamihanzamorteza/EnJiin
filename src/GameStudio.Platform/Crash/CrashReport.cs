using System.Text;
using GameStudio.Platform.Security;

namespace GameStudio.Platform.Crash;

/// <summary>
/// One unhandled exception as it is written to disk: who was running,
/// where it happened, what threw - with every secret redacted before
/// anything leaves the process. The report deliberately contains no
/// user name, machine name or environment variables: the owner of the
/// machine reading the file learns what crashed, not who else shares
/// the machine.
/// </summary>
/// <param name="ProductName">The product that crashed, for example <c>EnJiin</c>.</param>
/// <param name="ProductVersion">The full informational version of the build.</param>
/// <param name="TimestampUtc">When the exception was caught.</param>
/// <param name="Source">Where it surfaced, for example <c>AppDomain.UnhandledException</c>.</param>
/// <param name="ExceptionType">The type name of the exception.</param>
/// <param name="Message">The redacted exception message.</param>
/// <param name="StackTrace">The redacted stack trace.</param>
/// <param name="InnerExceptions">The redacted inner-exception chain, outermost first.</param>
public sealed record CrashReport(
    string ProductName,
    string ProductVersion,
    DateTimeOffset TimestampUtc,
    string Source,
    string ExceptionType,
    string Message,
    string StackTrace,
    IReadOnlyList<string> InnerExceptions)
{
    /// <summary>
    /// Builds a report from an exception, redacting secrets in the
    /// message, the stack and every inner exception.
    /// </summary>
    /// <param name="exception">The exception that escaped the app.</param>
    /// <param name="productName">The product that crashed.</param>
    /// <param name="productVersion">The full informational version.</param>
    /// <param name="source">Where the exception surfaced.</param>
    /// <param name="timestampUtc">When it was caught.</param>
    /// <returns>The immutable, redacted report.</returns>
    public static CrashReport From(
        Exception exception,
        string productName,
        string productVersion,
        string source,
        DateTimeOffset timestampUtc)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentException.ThrowIfNullOrWhiteSpace(productName);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        var inner = new List<string>();
        for (var current = exception.InnerException; current is not null; current = current.InnerException)
        {
            inner.Add(
                $"Type: {current.GetType().FullName}{Environment.NewLine}" +
                $"Message: {SecretRedactor.Redact(current.Message)}{Environment.NewLine}" +
                $"Stack: {SecretRedactor.Redact(current.StackTrace)}");
        }

        return new CrashReport(
            productName,
            productVersion,
            timestampUtc,
            source,
            exception.GetType().FullName ?? exception.GetType().Name,
            SecretRedactor.Redact(exception.Message),
            SecretRedactor.Redact(exception.StackTrace),
            inner);
    }

    /// <summary>
    /// Gets the file name for this report, unique down to the
    /// millisecond, for example <c>enjiin-crash-20261228-142536-117.txt</c>.
    /// </summary>
    public string FileName =>
        $"{ProductName.ToLowerInvariant()}-crash-{TimestampUtc:yyyyMMdd-HHmmss-fff}.txt";

    /// <summary>
    /// Renders the plain-text report written to disk and shown in the
    /// failure window.
    /// </summary>
    /// <returns>The full report text.</returns>
    public string Render()
    {
        var heading = ProductName + " crash report";
        var text = new StringBuilder()
            .AppendLine(heading)
            .AppendLine(new string('=', heading.Length))
            .AppendLine("Product: " + ProductName + " " + ProductVersion)
            .AppendLine("Utc time: " + TimestampUtc.ToString("O"))
            .AppendLine("Source: " + Source)
            .AppendLine(
                "Operating system: " + System.Runtime.InteropServices.RuntimeInformation.OSDescription
                + " (" + System.Runtime.InteropServices.RuntimeInformation.OSArchitecture + ")")
            .AppendLine(
                "Runtime: " + System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription)
            .AppendLine()
            .AppendLine("Exception")
            .AppendLine("---------")
            .AppendLine("Type: " + ExceptionType)
            .AppendLine("Message: " + Message)
            .Append("Stack: " + StackTrace);

        if (InnerExceptions.Count > 0)
        {
            text.AppendLine()
                .AppendLine()
                .AppendLine("Inner exceptions (outermost first)")
                .AppendLine(new string('-', 34));
            for (var index = 0; index < InnerExceptions.Count; index++)
            {
                text.AppendLine(InnerExceptions[index]);
            }
        }

        return text.ToString();
    }
}
