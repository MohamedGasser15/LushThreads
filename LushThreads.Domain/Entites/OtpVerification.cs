using LushThreads.Domain.Enums;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace LushThreads.Domain.Entites
{
    /// <summary>
    /// Persisted one-time password (OTP) verification record.
    /// Stores only an HMAC-SHA256 hash of the code, never plaintext.
    /// </summary>
    public class OtpVerification
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        public string UserId { get; set; } = string.Empty;

        [ForeignKey(nameof(UserId))]
        public ApplicationUser? User { get; set; }

        [Required]
        [MaxLength(128)]
        public string CodeHash { get; set; } = string.Empty;

        [Required]
        public OtpPurpose Purpose { get; set; }

        [MaxLength(256)]
        public string? Target { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime ExpiresAt { get; set; }

        public DateTime? ConsumedAt { get; set; }

        public int FailedAttempts { get; set; }

        public DateTime? InvalidatedAt { get; set; }
    }
}
