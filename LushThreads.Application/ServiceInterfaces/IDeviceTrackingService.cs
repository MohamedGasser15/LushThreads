using LushThreads.Application.ViewModels.Common;
using LushThreads.Domain.Entites;
using System.Threading.Tasks;

namespace LushThreads.Application.ServiceInterfaces
{
    /// <summary>
    /// Service for tracking user devices and login activities.
    /// </summary>
    public interface IDeviceTrackingService
    {
        /// <summary>
        /// Tracks user device information and logs security activity.
        /// </summary>
        /// <param name="user">The application user.</param>
        /// <param name="clientInfo">Client IP, user-agent, and optional device token extracted by the Presentation layer.</param>
        /// <returns>Returns the new or updated device token.</returns>
        Task<string> TrackUserDeviceAsync(ApplicationUser user, ClientRequestInfo clientInfo);

        /// <summary>
        /// Normalizes a client IP address string.
        /// </summary>
        string NormalizeIpAddress(string? rawIpAddress);
    }

}
