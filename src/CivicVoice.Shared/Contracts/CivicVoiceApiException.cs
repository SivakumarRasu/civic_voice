namespace CivicVoice.Shared.Contracts;

public sealed class CivicVoiceApiException(
    int statusCode,
    string title,
    string detail) : Exception(detail)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;
}
