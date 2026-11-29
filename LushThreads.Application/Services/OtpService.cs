using LushThreads.Application.Interfaces;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Domain.Entites;
using LushThreads.Domain.Enums;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using System.Text;

namespace LushThreads.Application.Services
{
    /// <summary>
    /// Database-backed OTP service using CSPRNG generation, HMAC-SHA256 hashing,
    /// constant-time comparison, resend cooldowns, and atomic single-use consumption.
    /// </summary>
    public class OtpService : IOtpService
    {
        private const int MinimumSecretBytes = 32;
        private readonly IOtpVerificationRepository _otpRepository;
        private readonly ILogger<OtpService> _logger;
        private readonly byte[] _hmacKey;
        private readonly TimeSpan _resendCooldown;
        private readonly int _maxRequestsPerWindow;
        private readonly TimeSpan _requestWindow;
        private readonly int _maxFailedAttempts;

        // Ephemeral fallback key only for local Development/Testing when Otp:SecretKey is not configured.
        private static readonly byte[] FallbackEphemeralKey = RandomNumberGenerator.GetBytes(MinimumSecretBytes);

        public OtpService(
            IOtpVerificationRepository otpRepository,
            IConfiguration configuration,
            ILogger<OtpService> logger,
            IHostEnvironment? environment = null)
        {
            _otpRepository = otpRepository;
            _logger = logger;
            _hmacKey = ResolveHmacKey(configuration, environment, logger);

            _resendCooldown = TimeSpan.FromSeconds(configuration.GetValue("Otp:ResendCooldownSeconds", 60));
            _maxRequestsPerWindow = configuration.GetValue("Otp:MaxRequestsPerWindow", 5);
            _requestWindow = TimeSpan.FromMinutes(configuration.GetValue("Otp:RequestWindowMinutes", 15));
            _maxFailedAttempts = configuration.GetValue("Otp:MaxFailedAttempts", 5);
        }

        /// <summary>
        /// Resolves and validates the OTP HMAC secret key.
        /// Requires a stable, non-placeholder secret (&gt;= 32 UTF-8 bytes) outside Development and Testing.
        /// </summary>
        public static byte[] ResolveHmacKey(
            IConfiguration configuration,
            IHostEnvironment? environment,
            ILogger? logger = null)
        {
            var configuredSecret = configuration["Otp:SecretKey"];
            var isValid = IsValidSecret(configuredSecret);
            if (isValid)
            {
                return Encoding.UTF8.GetBytes(configuredSecret!);
            }

            var allowEphemeralFallback = environment is not null &&
                (environment.IsDevelopment() || environment.IsEnvironment("Testing"));

            if (allowEphemeralFallback)
            {
                logger?.LogWarning(
                    "Otp:SecretKey is missing, placeholder, or shorter than {MinBytes} bytes. Using ephemeral per-process HMAC key for {EnvironmentName}.",
                    MinimumSecretBytes,
                    environment!.EnvironmentName);
                return FallbackEphemeralKey;
            }

            throw new InvalidOperationException(
                $"Otp:SecretKey must be configured with a non-placeholder secret of at least {MinimumSecretBytes} UTF-8 bytes in '{environment?.EnvironmentName ?? "Production"}' environment.");
        }

        private static bool IsValidSecret(string? secret)
        {
            if (string.IsNullOrWhiteSpace(secret))
                return false;

            if (secret.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase) ||
                secret.Contains("PLACEHOLDER", StringComparison.OrdinalIgnoreCase))
                return false;

            if (Encoding.UTF8.GetByteCount(secret) < MinimumSecretBytes)
                return false;

            // Reject trivial repeated-character secrets
            return secret.Distinct().Count() >= 4;
        }

        public async Task<OtpGenerationResult> GenerateOtpAsync(
            string userId,
            OtpPurpose purpose,
            string? target = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return new OtpGenerationResult(false, "Invalid user.", null);

            var nowUtc = DateTime.UtcNow;
            var normalizedTarget = NormalizeTarget(target);

            // Enforce resend cooldown
            var lastCreatedAt = await _otpRepository.GetLatestCreatedAtAsync(userId, purpose, cancellationToken);
            if (lastCreatedAt.HasValue && (nowUtc - lastCreatedAt.Value) < _resendCooldown)
            {
                return new OtpGenerationResult(false, "Please wait before requesting a new code.", null);
            }

            // Enforce request window limit so resending cannot bypass brute-force protection
            var recentCount = await _otpRepository.CountRecentRequestsAsync(
                userId,
                purpose,
                nowUtc - _requestWindow,
                cancellationToken);

            if (recentCount >= _maxRequestsPerWindow)
            {
                _logger.LogWarning("OTP request limit reached for user {UserId} and purpose {Purpose}.", userId, purpose);
                return new OtpGenerationResult(false, "Too many verification code requests. Please try again later.", null);
            }

            // Invalidate any previous active OTPs for this user and purpose
            await _otpRepository.InvalidateActiveAsync(userId, purpose, nowUtc, cancellationToken);

            // Opportunistic lightweight cleanup of stale OTP records older than 24 hours
            await _otpRepository.DeleteExpiredOrConsumedAsync(nowUtc.AddHours(-24), cancellationToken);

            var code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString("D6");
            var codeHash = ComputeHashHex(userId, purpose, normalizedTarget, code);
            var lifetime = GetLifetimeForPurpose(purpose);

            var entity = new OtpVerification
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                CodeHash = codeHash,
                Purpose = purpose,
                Target = normalizedTarget,
                CreatedAt = nowUtc,
                ExpiresAt = nowUtc.Add(lifetime),
                FailedAttempts = 0
            };

            await _otpRepository.CreateAsync(entity, cancellationToken);

            _logger.LogInformation("Generated OTP for user {UserId} and purpose {Purpose}.", userId, purpose);
            return new OtpGenerationResult(true, null, code);
        }

        public async Task<OtpVerificationResult> VerifyOtpAsync(
            string userId,
            OtpPurpose purpose,
            string? code,
            string? target = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(code))
                return new OtpVerificationResult(false, "Invalid or expired verification code.");

            var trimmedCode = code.Trim();
            var nowUtc = DateTime.UtcNow;
            var normalizedTarget = NormalizeTarget(target);

            var otp = await _otpRepository.GetLatestActiveAsync(userId, purpose, normalizedTarget, cancellationToken);
            if (otp == null || otp.ExpiresAt <= nowUtc || otp.FailedAttempts >= _maxFailedAttempts)
            {
                return new OtpVerificationResult(false, "Invalid or expired verification code.");
            }

            var expectedHashBytes = Convert.FromHexString(otp.CodeHash);
            var actualHashBytes = ComputeHashBytes(userId, purpose, normalizedTarget, trimmedCode);

            if (!CryptographicOperations.FixedTimeEquals(expectedHashBytes, actualHashBytes))
            {
                var attempts = await _otpRepository.IncrementFailedAttemptsAsync(otp.Id, _maxFailedAttempts, nowUtc, cancellationToken);
                _logger.LogWarning(
                    "Invalid OTP attempt {Attempts}/{MaxAttempts} for user {UserId} and purpose {Purpose}.",
                    attempts, _maxFailedAttempts, userId, purpose);

                return new OtpVerificationResult(false, "Invalid or expired verification code.");
            }

            var consumed = await _otpRepository.TryConsumeAsync(otp.Id, nowUtc, _maxFailedAttempts, cancellationToken);
            if (!consumed)
            {
                return new OtpVerificationResult(false, "Invalid or expired verification code.");
            }

            _logger.LogInformation("Verified and consumed OTP for user {UserId} and purpose {Purpose}.", userId, purpose);
            return new OtpVerificationResult(true, null);
        }

        public async Task InvalidateActiveOtpsAsync(
            string userId,
            OtpPurpose purpose,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return;

            await _otpRepository.InvalidateActiveAsync(userId, purpose, DateTime.UtcNow, cancellationToken);
        }

        private string ComputeHashHex(string userId, OtpPurpose purpose, string? normalizedTarget, string code)
        {
            return Convert.ToHexString(ComputeHashBytes(userId, purpose, normalizedTarget, code));
        }

        private byte[] ComputeHashBytes(string userId, OtpPurpose purpose, string? normalizedTarget, string code)
        {
            var payload = $"{userId}:{(int)purpose}:{normalizedTarget ?? string.Empty}:{code}";
            using var hmac = new HMACSHA256(_hmacKey);
            return hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
        }

        private static string? NormalizeTarget(string? target) =>
            string.IsNullOrWhiteSpace(target) ? null : target.Trim().ToLowerInvariant();

        private static TimeSpan GetLifetimeForPurpose(OtpPurpose purpose) => purpose switch
        {
            OtpPurpose.TwoFactorAuthentication => TimeSpan.FromMinutes(5),
            OtpPurpose.EmailVerification => TimeSpan.FromMinutes(15),
            OtpPurpose.PasswordReset => TimeSpan.FromMinutes(15),
            _ => TimeSpan.FromMinutes(10)
        };
    }
}
