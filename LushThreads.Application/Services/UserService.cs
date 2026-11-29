using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.ViewModels.Common;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using LushThreads.Application.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace LushThreads.Application.Services
{
    /// <summary>
    /// Service for user management operations using Identity and DbContext.
    /// </summary>
    public class UserService : IUserService
    {
        #region Fields

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IRoleRepository _roleRepository;
        private readonly IUserDeviceRepository _userDeviceRepository; // Assuming UserDevice exists
        private readonly IOrderRepository? _orderRepository;
        private readonly IAdminActivityService _adminActivityService;
        private readonly ILogger<UserService> _logger;

        #endregion

        #region Constructor

        public UserService(
            UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager,
            IRoleRepository roleRepository,
            IUserDeviceRepository userDeviceRepository,
            IAdminActivityService adminActivityService,
            ILogger<UserService> logger,
            IOrderRepository? orderRepository = null)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _roleRepository = roleRepository;
            _userDeviceRepository = userDeviceRepository;
            _orderRepository = orderRepository;
            _adminActivityService = adminActivityService;
            _logger = logger;
        }

        #endregion

        #region Private Methods

        /// <summary>
        /// Populates the Role property for each user based on their assigned roles.
        /// </summary>
        private async Task PopulateUserRolesAsync(IEnumerable<ApplicationUser> users)
        {
            var rolesMap = await _roleRepository.GetUserRolesMapAsync();
            foreach (var user in users)
            {
                user.Role = rolesMap.TryGetValue(user.Id, out var role) ? role : "None";
            }
        }

        /// <summary>
        /// Gets a list of all roles as SelectOptionDto for dropdowns.
        /// </summary>
        public Task<IEnumerable<SelectOptionDto>> GetRoleOptionsAsync()
        {
            var roles = _roleManager.Roles.ToList();
            IEnumerable<SelectOptionDto> result = roles
                .Select(r => new SelectOptionDto(r.Id, r.Name ?? string.Empty))
                .ToList();
            return Task.FromResult(result);
        }

        #endregion

        #region Public Methods

        /// <inheritdoc />
        public async Task<IEnumerable<ApplicationUser>> GetAllUsersAsync()
        {
            _logger.LogDebug("Retrieving all users.");
            var users = _userManager.Users.ToList();
            await PopulateUserRolesAsync(users);
            _logger.LogDebug("Retrieved {Count} users.", users.Count);
            return users;
        }

        /// <inheritdoc />
        public async Task<ApplicationUser?> GetUserForEditAsync(string userId)
        {
            _logger.LogDebug("Retrieving user {UserId} for edit.", userId);
            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
            {
                _logger.LogWarning("User {UserId} not found.", userId);
                return null;
            }

            // Populate role information
            var userRoles = await _userManager.GetRolesAsync(user);
            if (userRoles.Any())
            {
                var role = await _roleManager.FindByNameAsync(userRoles.First());
                user.RoleId = role?.Id;
            }

            return user;
        }

        /// <inheritdoc />
        public async Task<bool> UpdateUserAsync(ApplicationUser updatedUser, string currentUserId, string ipAddress)
        {
            try
            {
                _logger.LogInformation("Updating user {UserId} by admin {AdminId}.", updatedUser.Id, currentUserId);

                // Fetch existing user
                var user = await _userManager.FindByIdAsync(updatedUser.Id);
                if (user == null)
                {
                    _logger.LogWarning("User {UserId} not found for update.", updatedUser.Id);
                    return false;
                }

                // Protect shared demo admin from role demotion/removal
                if (SD.IsDemoAdmin(user.Email) && updatedUser.RoleId != null)
                {
                    var requestedRole = await _roleManager.FindByIdAsync(updatedUser.RoleId);
                    if (requestedRole == null || !string.Equals(requestedRole.Name, SD.Admin, StringComparison.OrdinalIgnoreCase))
                    {
                        _logger.LogWarning("Blocked attempt to change role of demo admin user {UserId}.", user.Id);
                        return false;
                    }
                }

                // Update name
                user.Name = updatedUser.Name;

                // Update role if changed
                var currentRoles = await _userManager.GetRolesAsync(user);
                if (updatedUser.RoleId != null)
                {
                    var newRole = await _roleManager.FindByIdAsync(updatedUser.RoleId);
                    if (newRole != null && !string.IsNullOrEmpty(newRole.Name))
                    {
                        if (currentRoles.Any())
                        {
                            await _userManager.RemoveFromRolesAsync(user, currentRoles);
                        }
                        await _userManager.AddToRoleAsync(user, newRole.Name);
                    }
                }

                // Save user update
                var result = await _userManager.UpdateAsync(user);
                if (!result.Succeeded)
                {
                    _logger.LogError("Failed to update user {UserId}: {Errors}", updatedUser.Id, string.Join(", ", result.Errors));
                    return false;
                }

                // Log activity
                await _adminActivityService.LogActivityAsync(
                    currentUserId,
                    "EditUser",
                    $"Edit User (Email: '{user.Email}')",
                    ipAddress);

                _logger.LogInformation("User {UserId} updated successfully.", updatedUser.Id);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating user {UserId}.", updatedUser.Id);
                return false;
            }
        }

        /// <inheritdoc />
        public async Task<bool> DeleteUserAsync(string userId, string currentUserId, string ipAddress)
        {
            try
            {
                _logger.LogInformation("Deleting user {UserId} by admin {AdminId}.", userId, currentUserId);

                // Fetch user
                var user = await _userManager.FindByIdAsync(userId);
                if (user == null)
                {
                    _logger.LogWarning("User {UserId} not found for deletion.", userId);
                    return false;
                }

                if (SD.IsDemoAdmin(user.Email))
                {
                    _logger.LogWarning("Blocked attempt to delete demo admin user {UserId}.", userId);
                    return false;
                }

                if (string.Equals(userId, currentUserId, StringComparison.Ordinal))
                {
                    _logger.LogWarning("Blocked self-deletion attempt by admin {AdminId}.", currentUserId);
                    return false;
                }

                var actingAdmin = await _userManager.FindByIdAsync(currentUserId);
                if (actingAdmin != null && SD.IsDemoAdmin(actingAdmin.Email) &&
                    await _userManager.IsInRoleAsync(user, SD.Admin))
                {
                    _logger.LogWarning("Blocked attempt by demo admin {AdminId} to delete admin user {UserId}.", currentUserId, userId);
                    return false;
                }

                if (_orderRepository != null && await _orderRepository.AnyAsync(o => o.ApplicationUserId == userId))
                {
                    _logger.LogWarning("Blocked deletion of user {UserId} because historical orders exist.", userId);
                    return false;
                }

                // Delete associated user devices (if any)
                var userDevices = await _userDeviceRepository.GetAllAsync(d => d.UserId == userId);
                if (userDevices.Any())
                {
                    await _userDeviceRepository.DeleteRangeAsync(userDevices);
                }

                // Delete user
                var result = await _userManager.DeleteAsync(user);
                if (!result.Succeeded)
                {
                    _logger.LogError("Failed to delete user {UserId}: {Errors}", userId, string.Join(", ", result.Errors));
                    return false;
                }

                // Log activity
                await _adminActivityService.LogActivityAsync(
                    currentUserId,
                    "DeleteUser",
                    $"Delete User (Email: '{user.Email}')",
                    ipAddress);

                _logger.LogInformation("User {UserId} deleted successfully.", userId);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting user {UserId}.", userId);
                return false;
            }
        }

        /// <inheritdoc />
        public async Task<(bool Success, bool IsLocked, string UserName)> LockUnlockUserAsync(string userId, string currentUserId, string ipAddress)
        {
            try
            {
                _logger.LogInformation("Lock/unlock user {UserId} by admin {AdminId}.", userId, currentUserId);

                var user = await _userManager.FindByIdAsync(userId);
                if (user == null)
                {
                    _logger.LogWarning("User {UserId} not found for lock/unlock.", userId);
                    return (false, false, null!);
                }

                if (SD.IsDemoAdmin(user.Email))
                {
                    _logger.LogWarning("Blocked attempt to lock/unlock demo admin user {UserId}.", userId);
                    return (false, false, user.Name);
                }

                bool isCurrentlyLocked = user.LockoutEnd != null && user.LockoutEnd > DateTimeOffset.UtcNow;
                bool newLockStatus;

                if (isCurrentlyLocked)
                {
                    // Unlock
                    user.LockoutEnd = DateTimeOffset.UtcNow;
                    newLockStatus = false;
                    await _adminActivityService.LogActivityAsync(
                        currentUserId,
                        "UnlockUser",
                        $"Unlock User (Email: '{user.Email}')",
                        ipAddress);
                }
                else
                {
                    // Lock for 10 days
                    user.LockoutEnd = DateTimeOffset.UtcNow.AddDays(10);
                    newLockStatus = true;
                    await _adminActivityService.LogActivityAsync(
                        currentUserId,
                        "LockUser",
                        $"Lock User (Email: '{user.Email}')",
                        ipAddress);
                }

                var result = await _userManager.UpdateAsync(user);
                if (!result.Succeeded)
                {
                    _logger.LogError("Failed to update lock status for user {UserId}.", userId);
                    return (false, newLockStatus, user.Name);
                }

                _logger.LogInformation("User {UserId} lock status set to {IsLocked}.", userId, newLockStatus);
                return (true, newLockStatus, user.Name);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error toggling lock for user {UserId}.", userId);
                return (false, false, string.Empty);
            }
        }

        #endregion
    }
}