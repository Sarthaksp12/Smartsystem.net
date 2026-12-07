namespace Smartsystem.Services;

public sealed class LocalProcessorException : Exception
{
    public LocalProcessorException(string message)
        : base(message)
    {
    }
}
