using Novolis.IO.GitHub;

namespace BooksWriterStudio.Services;

/// <summary>Device-flow prompt returned before the host polls for a token.</summary>
internal sealed class BookWorkSignIn
{
    internal BookWorkSignIn(DeviceCodeResponse device) => Device = device;

    internal DeviceCodeResponse Device { get; }

    public string UserCode => Device.UserCode;

    public string VerificationUrl => Device.VerificationUriComplete.ToString();
}
