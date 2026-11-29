namespace LushThreads.Domain.Enums
{
    /// <summary>
    /// Defines the supported purposes for one-time password (OTP) verifications.
    /// </summary>
    public enum OtpPurpose
    {
        PasswordReset = 1,
        EmailVerification = 2,
        TwoFactorAuthentication = 3
    }
}
