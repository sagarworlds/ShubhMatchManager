using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ShubhMatchManager.Data;
using ShubhMatchManager.Services;
using Xunit;

namespace ShubhMatchManager.Tests;

/// <summary>A database that cannot be read must neither open the app nor shut its owner out.</summary>
public class LockFailClosedTests
{
    [Fact]
    public async Task Unreadable_WithNothingRemembered_TheLockStaysOn()
    {
        using var dbEnv = new TestSqliteDb();
        var database = new BreakableFactory(dbEnv.Factory) { Remaining = 0 };
        var security = new SecurityService(database, preferences: NewPreferences());

        Assert.True(security.IsPinLockEnabled());
        Assert.True(await security.IsPinLockEnabledAsync());
        Assert.False(await security.ValidatePinAsync("123456"));
    }

    [Fact]
    public async Task Unreadable_AfterAPinWasSet_LocksAndAcceptsOnlyThatPin()
    {
        using var dbEnv = new TestSqliteDb();
        var database = new BreakableFactory(dbEnv.Factory);
        var preferences = NewPreferences();
        Assert.True(await new SecurityService(database, preferences: preferences).SetPinAsync("123456"));

        database.Remaining = 0;
        var nextLaunch = new SecurityService(database, preferences: preferences);

        Assert.True(nextLaunch.IsPinLockEnabled());
        Assert.False(await nextLaunch.ValidatePinAsync("000000"));
        Assert.True(await nextLaunch.ValidatePinAsync("123456"));
    }

    [Fact]
    public async Task Unreadable_AfterReadingThatThereIsNoPin_DoesNotShutTheUserOut()
    {
        using var dbEnv = new TestSqliteDb();
        var database = new BreakableFactory(dbEnv.Factory);
        var security = new SecurityService(database, preferences: NewPreferences());
        Assert.False(security.IsPinLockEnabled());

        database.Remaining = 0;

        Assert.False(security.IsPinLockEnabled());
        Assert.False(await security.IsPinLockEnabledAsync());
    }

    [Fact]
    public async Task OldStylePinHash_ThatCannotBeUpgraded_StillUnlocks()
    {
        using var dbEnv = new TestSqliteDb();
        await using (var context = dbEnv.Factory.CreateDbContext())
        {
            var settings = (await context.AppSettings.FindAsync(1))!;
            settings.IsPinEnabled = true;
            settings.PinSalt = "salt";
            settings.PinHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("123456salt")));
            await context.SaveChangesAsync();
        }
        // Readable for the check of the PIN, broken by the time the stronger hash is written.
        var database = new BreakableFactory(dbEnv.Factory) { Remaining = 1 };

        var security = new SecurityService(database, preferences: NewPreferences());

        Assert.True(await security.ValidatePinAsync("123456"));
    }

    private static LockScreenShowingTests.InMemoryPreferences NewPreferences() => new();

    private sealed class BreakableFactory(IDbContextFactory<AppDbContext> inner) : IDbContextFactory<AppDbContext>
    {
        /// <summary>How many more contexts can be opened before the database stops being readable.</summary>
        public int Remaining { get; set; } = int.MaxValue;

        public AppDbContext CreateDbContext()
        {
            if (Remaining == 0) throw new SqliteException("database disk image is malformed", 11);
            Remaining--;
            return inner.CreateDbContext();
        }
    }
}
