using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ShubhMatchManager.Data;
using ShubhMatchManager.Models;

namespace ShubhMatchManager
{
    // Minimal stub so LockViewModel compiles in the headless net10.0 test project without XAML codegen.
    public class AppShell : Shell { }
}

namespace ShubhMatchManager.Tests
{
    internal sealed class TestSqliteDb : IDisposable
    {
        private readonly SqliteConnection _connection;
        public IDbContextFactory<AppDbContext> Factory { get; }

        public TestSqliteDb()
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            _connection.Open();

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_connection)
                .Options;

            Factory = new TestDbContextFactory(options);
            using var db = Factory.CreateDbContext();
            DatabaseInitializer.Initialize(db);
        }

        public void Dispose() => _connection.Dispose();

        private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
        {
            public AppDbContext CreateDbContext() => new(options);
        }

        public static Profile MakeProfile(string profileId, string name, Gender gender, int ageYears = 26) => new()
        {
            ProfileId = profileId,
            FullName = name,
            Gender = gender,
            DateOfBirth = DateTime.Today.AddYears(-ageYears),
            MaritalStatus = MaritalStatus.NeverMarried,
            Religion = "Hindu",
            Caste = "Maratha",
            Education = "Graduate (B.E./B.Tech.)",
            Occupation = "Engineer",
            City = "Pune",
            State = "Maharashtra",
            MobileNumber = "9876543210",
            IsActive = true,
            IsDeleted = false
        };
    }
}
