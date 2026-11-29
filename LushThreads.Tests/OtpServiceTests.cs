using LushThreads.Application.Services;
using LushThreads.Domain.Entites;
using LushThreads.Domain.Enums;
using LushThreads.Infrastructure.Data;
using LushThreads.Infrastructure.Persistence.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace LushThreads.Tests
{
    public class OtpServiceTests
    {
        private static (ApplicationDbContext Db, OtpVerificationRepository Repo, OtpService Service) CreateSut(
            int cooldownSeconds = 0,
            int maxRequests = 5,
            int maxFailedAttempts = 5)
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            var db = new ApplicationDbContext(options);
            var repo = new OtpVerificationRepository(db, NullLogger<Repository<OtpVerification>>.Instance);

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Otp:SecretKey"] = "unit-test-hmac-secret-key-at-least-32-bytes-long",
                    ["Otp:ResendCooldownSeconds"] = cooldownSeconds.ToString(),
                    ["Otp:MaxRequestsPerWindow"] = maxRequests.ToString(),
                    ["Otp:RequestWindowMinutes"] = "15",
                    ["Otp:MaxFailedAttempts"] = maxFailedAttempts.ToString()
                })
                .Build();

            var service = new OtpService(repo, config, NullLogger<OtpService>.Instance);
            return (db, repo, service);
        }

        [Fact]
        public async Task GenerateAndVerify_SucceedsOnce_NeverStoresPlaintext_AndPreventsReplay()
        {
            var (db, _, sut) = CreateSut();

            var gen = await sut.GenerateOtpAsync("u-1", OtpPurpose.PasswordReset, "User@Test.com");
            Assert.True(gen.Success);
            Assert.NotNull(gen.Code);
            Assert.Equal(6, gen.Code!.Length);

            var stored = await db.OtpVerifications.SingleAsync();
            Assert.NotEqual(gen.Code, stored.CodeHash);
            Assert.DoesNotContain(gen.Code, stored.CodeHash);
            Assert.Equal("user@test.com", stored.Target);

            var firstVerify = await sut.VerifyOtpAsync("u-1", OtpPurpose.PasswordReset, gen.Code, "user@test.com");
            Assert.True(firstVerify.Success);

            var replayVerify = await sut.VerifyOtpAsync("u-1", OtpPurpose.PasswordReset, gen.Code, "user@test.com");
            Assert.False(replayVerify.Success);
        }

        [Fact]
        public async Task VerifyOtp_Fails_WhenExpired()
        {
            var (db, _, sut) = CreateSut();

            var gen = await sut.GenerateOtpAsync("u-1", OtpPurpose.EmailVerification, "u@test.com");
            var entity = await db.OtpVerifications.SingleAsync();
            entity.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();

            var verify = await sut.VerifyOtpAsync("u-1", OtpPurpose.EmailVerification, gen.Code, "u@test.com");
            Assert.False(verify.Success);
        }

        [Fact]
        public async Task GenerateOtp_InvalidatesPreviousActiveOtp()
        {
            var (db, _, sut) = CreateSut(cooldownSeconds: 0);

            var first = await sut.GenerateOtpAsync("u-1", OtpPurpose.TwoFactorAuthentication, "u@test.com");
            var second = await sut.GenerateOtpAsync("u-1", OtpPurpose.TwoFactorAuthentication, "u@test.com");

            Assert.True(first.Success);
            Assert.True(second.Success);

            var oldVerify = await sut.VerifyOtpAsync("u-1", OtpPurpose.TwoFactorAuthentication, first.Code, "u@test.com");
            Assert.False(oldVerify.Success);

            var newVerify = await sut.VerifyOtpAsync("u-1", OtpPurpose.TwoFactorAuthentication, second.Code, "u@test.com");
            Assert.True(newVerify.Success);
            Assert.Equal(2, await db.OtpVerifications.CountAsync());
        }

        [Fact]
        public async Task VerifyOtp_EnforcesPurposeAndTargetIsolation()
        {
            var (_, _, sut) = CreateSut();

            var gen = await sut.GenerateOtpAsync("u-1", OtpPurpose.PasswordReset, "a@test.com");

            var wrongPurpose = await sut.VerifyOtpAsync("u-1", OtpPurpose.EmailVerification, gen.Code, "a@test.com");
            var wrongTarget = await sut.VerifyOtpAsync("u-1", OtpPurpose.PasswordReset, gen.Code, "b@test.com");
            var wrongUser = await sut.VerifyOtpAsync("u-2", OtpPurpose.PasswordReset, gen.Code, "a@test.com");

            Assert.False(wrongPurpose.Success);
            Assert.False(wrongTarget.Success);
            Assert.False(wrongUser.Success);

            var valid = await sut.VerifyOtpAsync("u-1", OtpPurpose.PasswordReset, gen.Code, "a@test.com");
            Assert.True(valid.Success);
        }

        [Fact]
        public async Task VerifyOtp_InvalidatesAfterMaxFailedAttempts()
        {
            var (_, _, sut) = CreateSut(maxFailedAttempts: 3);

            var gen = await sut.GenerateOtpAsync("u-1", OtpPurpose.PasswordReset, "u@test.com");
            Assert.False((await sut.VerifyOtpAsync("u-1", OtpPurpose.PasswordReset, "000000", "u@test.com")).Success);
            Assert.False((await sut.VerifyOtpAsync("u-1", OtpPurpose.PasswordReset, "000001", "u@test.com")).Success);
            Assert.False((await sut.VerifyOtpAsync("u-1", OtpPurpose.PasswordReset, "000002", "u@test.com")).Success);

            // Even the real code must now fail after 3 invalid attempts
            var afterLock = await sut.VerifyOtpAsync("u-1", OtpPurpose.PasswordReset, gen.Code, "u@test.com");
            Assert.False(afterLock.Success);
        }

        [Fact]
        public async Task GenerateOtp_EnforcesResendCooldownAndRequestWindowLimit()
        {
            var (_, _, sutWithCooldown) = CreateSut(cooldownSeconds: 60, maxRequests: 5);
            Assert.True((await sutWithCooldown.GenerateOtpAsync("u-1", OtpPurpose.EmailVerification, "u@test.com")).Success);
            var immediateResend = await sutWithCooldown.GenerateOtpAsync("u-1", OtpPurpose.EmailVerification, "u@test.com");
            Assert.False(immediateResend.Success);

            var (_, _, sutWithWindow) = CreateSut(cooldownSeconds: 0, maxRequests: 2);
            Assert.True((await sutWithWindow.GenerateOtpAsync("u-2", OtpPurpose.PasswordReset, "u@test.com")).Success);
            Assert.True((await sutWithWindow.GenerateOtpAsync("u-2", OtpPurpose.PasswordReset, "u@test.com")).Success);
            var third = await sutWithWindow.GenerateOtpAsync("u-2", OtpPurpose.PasswordReset, "u@test.com");
            Assert.False(third.Success);
        }

        [Fact]
        public async Task VerifyOtp_AllowsOnlyOneSuccessUnderConcurrentRequests()
        {
            var (_, _, sut) = CreateSut();
            var gen = await sut.GenerateOtpAsync("u-1", OtpPurpose.TwoFactorAuthentication, "u@test.com");

            var tasks = Enumerable.Range(0, 10)
                .Select(_ => sut.VerifyOtpAsync("u-1", OtpPurpose.TwoFactorAuthentication, gen.Code, "u@test.com"))
                .ToArray();

            var results = await Task.WhenAll(tasks);
            Assert.Equal(1, results.Count(r => r.Success));
            Assert.Equal(9, results.Count(r => !r.Success));
        }
    }
}
