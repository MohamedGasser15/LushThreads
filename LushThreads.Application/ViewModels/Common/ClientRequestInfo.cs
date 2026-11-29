namespace LushThreads.Application.ViewModels.Common
{
    /// <summary>
    /// Provider-independent client request metadata extracted by the Presentation layer.
    /// </summary>
    public sealed record ClientRequestInfo(
        string? ClientIpAddress,
        string? UserAgent,
        string? DeviceToken = null);
}
