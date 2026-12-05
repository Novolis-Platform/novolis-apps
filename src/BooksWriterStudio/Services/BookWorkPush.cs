using Novolis.IO.Git;

namespace BooksWriterStudio.Services;

/// <summary>Result of preparing a commit and, when the push succeeded, the close choice.</summary>
internal sealed class BookWorkPush
{
    public BookWorkPush(string message, GitOperationResult result, bool closed, string? closeError)
    {
        Message = message;
        Result = result;
        Closed = closed;
        CloseError = closeError;
    }

    public string Message { get; }

    public GitOperationResult Result { get; }

    public bool Closed { get; }

    public string? CloseError { get; }
}
