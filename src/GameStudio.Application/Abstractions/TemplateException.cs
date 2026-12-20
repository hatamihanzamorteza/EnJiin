namespace GameStudio.Application;

/// <summary>
/// Thrown when a template or template pack is missing, malformed or fails to
/// load. Reserved for configuration errors that must not be silently
/// swallowed; use case validation failures surface as
/// <see cref="GameStudio.SharedKernel.Result"/> failures instead.
/// </summary>
public class TemplateException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TemplateException"/>
    /// class with the specified message.
    /// </summary>
    /// <param name="message">The message describing the template failure.</param>
    public TemplateException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TemplateException"/>
    /// class with the specified message and inner exception.
    /// </summary>
    /// <param name="message">The message describing the template failure.</param>
    /// <param name="inner">The exception that caused the template failure.</param>
    public TemplateException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
