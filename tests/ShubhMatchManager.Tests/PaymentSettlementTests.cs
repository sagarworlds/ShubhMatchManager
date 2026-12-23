using Microsoft.EntityFrameworkCore;
using ShubhMatchManager.Features.Marriages;
using ShubhMatchManager.Features.Payments;
using ShubhMatchManager.Features.Settings;
using ShubhMatchManager.Models;
using ShubhMatchManager.Services;
using Xunit;

namespace ShubhMatchManager.Tests;

public class PaymentSettlementTests
{
    [Fact]
    public async Task SettlePendingDues_Charge5000_Pay2000_ThenCollect3000_ReachesZeroBalanceWithoutNewCharge()
    {
        using var dbEnv = new TestSqliteDb();
        await using (var db = dbEnv.Factory.CreateDbContext())
        {
            db.Profiles.Add(TestSqliteDb.MakeProfile("M0001", "Aarav Sharma", Gender.Male));
            await db.SaveChangesAsync();
        }

        var paymentService = new PaymentService(dbEnv.Factory);
        var profileId = 1;
        var payment = await paymentService.GetOrCreatePaymentAsync(profileId, PaymentSide.Groom);

        var janDate = new DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc);
        var marDate = new DateTime(2026, 3, 20, 0, 0, 0, DateTimeKind.Utc);

        await paymentService.RecordPaymentAsync(
            payment.Id,
            FeeCategory.RegistrationFeeId,
            chargedAmount: 5000m,
            quantity: 1,
            paidAmount: 2000m,
            notes: "Initial part payment",
            customTitle: null,
            mode: PaymentMode.Cash,
            receipt: "REC-001",
            date: janDate);

        var mid = await paymentService.GetPaymentAsync(profileId, PaymentSide.Groom);
        Assert.NotNull(mid);
        Assert.Equal(5000m, mid!.TotalCharged);
        Assert.Equal(2000m, mid.TotalPaid);
        Assert.Equal(3000m, mid.Balance);
        Assert.Single(mid.LineItems);
        Assert.Equal(3000m, mid.LineItems.Single().BalanceDue);

        // Collect remaining ₹3,000 later without creating a new charge
        await paymentService.AddPaymentHistoryAsync(
            payment.Id,
            amount: 3000m,
            mode: PaymentMode.UPI,
            receipt: "REC-002",
            notes: "Final settlement",
            date: marDate);

        var settled = await paymentService.GetPaymentAsync(profileId, PaymentSide.Groom);
        Assert.NotNull(settled);
        Assert.Equal(5000m, settled!.TotalCharged);
        Assert.Equal(5000m, settled.TotalPaid);
        Assert.Equal(0m, settled.Balance);
        Assert.Single(settled.LineItems);
        Assert.Equal(5000m, settled.LineItems.Single().PaidAmount);
        Assert.Equal(0m, settled.LineItems.Single().BalanceDue);
        Assert.Equal(2, settled.History.Count);

        var pending = await paymentService.GetPendingPaymentsAsync();
        Assert.Empty(pending);

        var reportService = new ReportService(dbEnv.Factory);
        var monthly = await reportService.GetMonthlyIncomeAsync(2026);
        Assert.Equal(2000m, monthly["Jan"]);
        Assert.Equal(3000m, monthly["Mar"]);
    }

    [Fact]
    public async Task AddPaymentHistory_RejectsOverpaymentBeyondRemainingBalance()
    {
        using var dbEnv = new TestSqliteDb();
        await using (var db = dbEnv.Factory.CreateDbContext())
        {
            db.Profiles.Add(TestSqliteDb.MakeProfile("M0001", "Rohan Patil", Gender.Male));
            await db.SaveChangesAsync();
        }

        var paymentService = new PaymentService(dbEnv.Factory);
        var payment = await paymentService.GetOrCreatePaymentAsync(1, PaymentSide.Groom);
        await paymentService.RecordPaymentAsync(
            payment.Id, FeeCategory.RegistrationFeeId, 5000m, 1, 2000m, null, null, PaymentMode.Cash, null, DateTime.Today);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            paymentService.AddPaymentHistoryAsync(payment.Id, 3001m, PaymentMode.Cash, null, null));

        var after = await paymentService.GetPaymentAsync(1, PaymentSide.Groom);
        Assert.Equal(3000m, after!.Balance);
        Assert.Single(after.History);
    }

    [Fact]
    public async Task AddPaymentHistory_ReconcilesAcrossMultipleLineItems()
    {
        using var dbEnv = new TestSqliteDb();
        await using (var db = dbEnv.Factory.CreateDbContext())
        {
            db.Profiles.Add(TestSqliteDb.MakeProfile("M0001", "Pranav Kulkarni", Gender.Male));
            await db.SaveChangesAsync();
        }

        var paymentService = new PaymentService(dbEnv.Factory);
        var payment = await paymentService.GetOrCreatePaymentAsync(1, PaymentSide.Groom);

        await paymentService.RecordPaymentAsync(
            payment.Id, FeeCategory.RegistrationFeeId, 3000m, 1, 1000m, null, null, PaymentMode.Cash, "R1", DateTime.Today);
        await paymentService.RecordPaymentAsync(
            payment.Id, FeeCategory.MatchingFeeId, 2000m, 1, 0m, null, null, PaymentMode.Cash, null, DateTime.Today);

        await paymentService.AddPaymentHistoryAsync(payment.Id, 3000m, PaymentMode.Bank, "R2", "Settled reg + partial match");

        var after = await paymentService.GetPaymentAsync(1, PaymentSide.Groom);
        Assert.NotNull(after);
        Assert.Equal(5000m, after!.TotalCharged);
        Assert.Equal(4000m, after.TotalPaid);
        Assert.Equal(1000m, after.Balance);

        var items = after.LineItems.OrderBy(li => li.Id).ToList();
        Assert.Equal(3000m, items[0].PaidAmount);
        Assert.Equal(0m, items[0].BalanceDue);
        Assert.Equal(1000m, items[1].PaidAmount);
        Assert.Equal(1000m, items[1].BalanceDue);
    }

    [Fact]
    public async Task AddPaymentViewModel_CollectMode_SettlesExistingDuesWithoutCreatingNewLineItem()
    {
        using var dbEnv = new TestSqliteDb();
        await using (var db = dbEnv.Factory.CreateDbContext())
        {
            db.Profiles.Add(TestSqliteDb.MakeProfile("M0001", "Siddharth Joshi", Gender.Male));
            await db.SaveChangesAsync();
        }

        var paymentService = new PaymentService(dbEnv.Factory);
        var profileService = new ProfileService(dbEnv.Factory, new FileStorageService());
        var payment = await paymentService.GetOrCreatePaymentAsync(1, PaymentSide.Groom);
        await paymentService.RecordPaymentAsync(
            payment.Id, FeeCategory.RegistrationFeeId, 5000m, 1, 2000m, null, null, PaymentMode.Cash, "R1", DateTime.Today);

        var vm = new AddPaymentViewModel(paymentService, profileService, new PageDialogService(), new AppLockNavigator())
        {
            ProfileIdStr = "1",
            SideStr = "Groom",
            ModeStr = "collect",
            IsPaymentOnly = true,
            ExistingBalance = 3000m,
            PaidAmount = 3000m,
            SelectedPaymentMode = PaymentMode.UPI,
            ReceiptNumber = "R2"
        };

        await vm.SaveCommand.ExecuteAsync(null);

        var updated = await paymentService.GetPaymentAsync(1, PaymentSide.Groom);
        Assert.NotNull(updated);
        Assert.Single(updated!.LineItems);
        Assert.Equal(2, updated.History.Count);
        Assert.Equal(0m, updated.Balance);
    }

    [Fact]
    public async Task AddPaymentViewModel_ClearingNullableNumericFields_DoesNotRetainStaleValues()
    {
        using var dbEnv = new TestSqliteDb();
        await using (var db = dbEnv.Factory.CreateDbContext())
        {
            db.Profiles.Add(TestSqliteDb.MakeProfile("M0001", "Kiran Deshmukh", Gender.Male));
            await db.SaveChangesAsync();
        }

        var paymentService = new PaymentService(dbEnv.Factory);
        var profileService = new ProfileService(dbEnv.Factory, new FileStorageService());
        var feeCategory = (await paymentService.GetActiveFeeCategoriesAsync()).First();

        var vm = new AddPaymentViewModel(paymentService, profileService, new PageDialogService(), new AppLockNavigator())
        {
            ProfileIdStr = "1",
            SideStr = "Groom",
            SelectedFeeCategory = feeCategory
        };

        // Simulate typing 2500 into PaidAmount, then clearing back to empty (null)
        vm.PaidAmount = 2500m;
        vm.PaidAmount = 2m;
        vm.PaidAmount = null;

        // Clearing Quantity to null must NOT snap back to 1 and must block save
        vm.Quantity = 3;
        vm.Quantity = null;
        Assert.Null(vm.Quantity);
        Assert.Equal(0m, vm.TotalCharged);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Null(await paymentService.GetPaymentAsync(1, PaymentSide.Groom));

        // With valid Quantity = 1 and cleared PaidAmount = null, saves ₹0 paid (not stale ₹2)
        vm.Quantity = 1;
        vm.ChargedAmount = 1000m;
        vm.ChargedAmount = null;
        Assert.Equal(0m, vm.TotalCharged);

        vm.ChargedAmount = 1000m;
        await vm.SaveCommand.ExecuteAsync(null);

        var saved = await paymentService.GetPaymentAsync(1, PaymentSide.Groom);
        Assert.NotNull(saved);
        Assert.Equal(1000m, saved!.TotalCharged);
        Assert.Equal(0m, saved.TotalPaid);
        Assert.Empty(saved.History);
    }

    [Fact]
    public async Task MarriageDetailViewModel_ClearingFinalPayments_UpdatesTotalAndSavesZero()
    {
        using var dbEnv = new TestSqliteDb();
        await using (var db = dbEnv.Factory.CreateDbContext())
        {
            var groom = TestSqliteDb.MakeProfile("M0001", "Groom", Gender.Male);
            var bride = TestSqliteDb.MakeProfile("F0001", "Bride", Gender.Female);
            db.Profiles.AddRange(groom, bride);
            await db.SaveChangesAsync();
            db.MatchRecords.Add(new MatchRecord { GroomProfileId = groom.Id, BrideProfileId = bride.Id });
            await db.SaveChangesAsync();
        }

        var matchService = new MatchService(dbEnv.Factory);
        var vm = new MarriageDetailViewModel(matchService, new PageDialogService()) { MatchRecordIdStr = "1" };

        vm.GroomFinalPayment = 5000m;
        vm.BrideFinalPayment = 3000m;
        Assert.Equal(8000m, vm.TotalFinalPayment);

        vm.GroomFinalPayment = null;
        Assert.Equal(3000m, vm.TotalFinalPayment);

        vm.BrideFinalPayment = null;
        Assert.Equal(0m, vm.TotalFinalPayment);

        await vm.SaveCommand.ExecuteAsync(null);

        var match = await matchService.GetByIdAsync(1);
        Assert.NotNull(match?.Marriage);
        Assert.Equal(0m, match!.Marriage!.FinalPaymentGroomSide);
        Assert.Equal(0m, match.Marriage.FinalPaymentBrideSide);
    }

    [Fact]
    public async Task SettingsViewModel_ClearingNewCategoryAmount_FailsValidationInsteadOfUsingStaleValue()
    {
        using var dbEnv = new TestSqliteDb();
        var paymentService = new PaymentService(dbEnv.Factory);
        var securityService = new SecurityService(dbEnv.Factory);
        var backupService = new StubBackupService();
        var vm = new SettingsViewModel(securityService, paymentService, new StubLocalizationService(), new StubBackupService(), dbEnv.Factory, new PageDialogService());

        int initialCount = (await paymentService.GetActiveFeeCategoriesAsync()).Count;

        vm.NewCategoryName = "Custom Charge";
        vm.NewCategoryAmount = 500m;
        vm.NewCategoryAmount = 5m;
        vm.NewCategoryAmount = null; // cleared Entry

        await vm.AddFeeCategoryCommand.ExecuteAsync(null);
        Assert.Equal(initialCount, (await paymentService.GetActiveFeeCategoriesAsync()).Count);
    }

    private sealed class StubLocalizationService : ILocalizationService
    {
        public string CurrentLanguage => "en";
        public event EventHandler? LanguageChanged { add { } remove { } }
        public string GetString(string key) => key;
        public void SetLanguage(string languageCode) { }
    }

    private sealed class StubBackupService : IBackupService
    {
        public Task<BackupItem?> CreateBackupAsync() => Task.FromResult<BackupItem?>(null);
        public Task<List<BackupItem>> GetBackupsAsync() => Task.FromResult(new List<BackupItem>());
        public Task<bool> RestoreBackupAsync(string backupFilePath) => Task.FromResult(false);
        public Task<bool> ImportAndRestoreBackupAsync(Stream sourceStream, string? sourceFileName = null) => Task.FromResult(false);
        public Task<bool> DeleteBackupAsync(string backupFilePath) => Task.FromResult(false);
        public Task<string?> CreateExportFileAsync(string backupFilePath) => Task.FromResult<string?>(null);
    }
}
