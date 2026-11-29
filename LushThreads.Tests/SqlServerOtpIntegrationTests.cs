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
    /// <summary>
    /// Verifies EF Core migrations and relational SQL Server OTP concurrency guarantees
    /// (atomic ExecuteUpdateAsync consumption, failed-attempt increments, and invalidation)
    /// against an isolated LocalDB test database that is created and dropped per test class run.
    /// </summary>
    public class SqlServerOtpIntegrationTests : IAsyncLifetime
    {
        private readonly string _databaseName = $"LushThreads_OtpTest_{Guid.NewGuid():N}";
        private string ConnectionString =>
            $"Server=(localdb)\\MSSQLLocalDB;Database={_databaseName};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

        public async Task InitializeAsync()
        {
            await using var db = CreateDbContext();
            await db.Database.MigrateAsync();

            db.Users.Add(new ApplicationUser
            {
                Id = "sql-user-1",
                UserName = "sqluser1@test.local",
                NormalizedUserName = "SQLUSER1@TEST.LOCAL",
                Email = "sqluser1@test.local",
                NormalizedEmail = "SQLUSER1@TEST.LOCAL",
                Name = "SQL Test User",
                SecurityStamp = Guid.NewGuid().ToString()
            });
            await db.SaveChangesAsync();
        }

        public async Task DisposeAsync()
        {
            await using var db = CreateDbContext();
            await db.Database.EnsureDeletedAsync();
        }

        private ApplicationDbContext CreateDbContext()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(ConnectionString)
                .Options;
            return new ApplicationDbContext(options);
        }

        private OtpService CreateService(
            ApplicationDbContext db,
            int cooldownSeconds = 0,
            int maxRequests = 5,
            int maxFailedAttempts = 5)
        {
            var repo = new OtpVerificationRepository(db, NullLogger<Repository<OtpVerification>>.Instance);
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Otp:SecretKey"] = "sql-server-integration-test-hmac-secret-key-32b",
                    ["Otp:ResendCooldownSeconds"] = cooldownSeconds.ToString(),
                    ["Otp:MaxRequestsPerWindow"] = maxRequests.ToString(),
                    ["Otp:RequestWindowMinutes"] = "15",
                    ["Otp:MaxFailedAttempts"] = maxFailedAttempts.ToString()
                })
                .Build();

            return new OtpService(repo, config, NullLogger<OtpService>.Instance);
        }

        [Fact]
        public async Task SqlServer_AtomicConsumption_AllowsExactlyOneWinnerAcrossConcurrentRequests()
        {
            string generatedCode;
            await using (var setupDb = CreateDbContext())
            {
                var setupService = CreateService(setupDb);
                var gen = await setupService.GenerateOtpAsync("sql-user-1", OtpPurpose.PasswordReset, "sqluser1@test.local");
                Assert.True(gen.Success);
                Assert.NotNull(gen.Code);
                generatedCode = gen.Code!;
            }

            // Simulate 10 concurrent HTTP verification requests with separate DbContexts
            var tasks = Enumerable.Range(0, 10).Select(async _ =>
            {
                await using var db = CreateDbContext();
                var svc = CreateService(db);
                return await svc.VerifyOtpAsync("sql-user-1", OtpPurpose.PasswordReset, generatedCode, "sqluser1@test.local");
            });

            var results = await Task.WhenAll(tasks);

            Assert.Equal(1, results.Count(r => r.Success));
            Assert.Equal(9, results.Count(r => !r.Success));

            await using var verifyDb = CreateDbContext();
            var record = await verifyDb.OtpVerifications
                .Where(o => o.UserId == "sql-user-1" && o.Purpose == OtpPurpose.PasswordReset)
                .OrderByDescending(o => o.CreatedAt)
                .FirstAsync();
            Assert.NotNull(record.ConsumedAt);
        }

        [Fact]
        public async Task SqlServer_ConcurrentWrongAttempts_InvalidateOtpAndBlockValidCode()
        {
            string generatedCode;
            await using (var setupDb = CreateDbContext())
            {
                var setupService = CreateService(setupDb, maxFailedAttempts: 5);
                var gen = await setupService.GenerateOtpAsync("sql-user-1", OtpPurpose.TwoFactorAuthentication);
                Assert.True(gen.Success);
                generatedCode = gen.Code!;
            }

            // 8 concurrent wrong attempts against maxFailedAttempts = 5
            var wrongTasks = Enumerable.Range(0, 8).Select(async _ =>
            {
                await using var db = CreateDbContext();
                var svc = CreateService(db, maxFailedAttempts: 5);
                return await svc.VerifyOtpAsync("sql-user-1", OtpPurpose.TwoFactorAuthentication, "000000");
            });

            var wrongResults = await Task.WhenAll(wrongTasks);
            Assert.All(wrongResults, r => Assert.False(r.Success));

            await using var checkDb = CreateDbContext();
            var checkSvc = CreateService(checkDb, maxFailedAttempts: 5);
            var validAfterLockout = await checkSvc.VerifyOtpAsync("sql-user-1", OtpPurpose.TwoFactorAuthentication, generatedCode);
            Assert.False(validAfterLockout.Success);

            var record = await checkDb.OtpVerifications
                .Where(o => o.UserId == "sql-user-1" && o.Purpose == OtpPurpose.TwoFactorAuthentication)
                .OrderByDescending(o => o.CreatedAt)
                .FirstAsync();
            Assert.NotNull(record.InvalidatedAt);
            Assert.True(record.FailedAttempts >= 5);
        }

        [Fact]
        public async Task SqlServer_ResendInvalidatesPreviousOtp_AndEnforcesWindowLimit()
        {
            await using var db = CreateDbContext();
            var svc = CreateService(db, cooldownSeconds: 0, maxRequests: 3);

            var first = await svc.GenerateOtpAsync("sql-user-1", OtpPurpose.EmailVerification, "new@test.local");
            var second = await svc.GenerateOtpAsync("sql-user-1", OtpPurpose.EmailVerification, "new@test.local");
            var third = await svc.GenerateOtpAsync("sql-user-1", OtpPurpose.EmailVerification, "new@test.local");
            var fourth = await svc.GenerateOtpAsync("sql-user-1", OtpPurpose.EmailVerification, "new@test.local");

            Assert.True(first.Success);
            Assert.True(second.Success);
            Assert.True(third.Success);
            Assert.False(fourth.Success); // MaxRequestsPerWindow = 3

            // Old codes must be invalidated
            var verifyFirst = await svc.VerifyOtpAsync("sql-user-1", OtpPurpose.EmailVerification, first.Code!, "new@test.local");
            Assert.False(verifyFirst.Success);

            // Latest active code must succeed once
            var verifyThird = await svc.VerifyOtpAsync("sql-user-1", OtpPurpose.EmailVerification, third.Code!, "new@test.local");
            Assert.True(verifyThird.Success);
        }
    }
}
