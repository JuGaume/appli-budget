using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace BudgetFoyer.Tests;

public sealed class BudgetRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly BudgetDbContext _db;
    private readonly BudgetRepository _repo;

    public BudgetRepositoryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<BudgetDbContext>().UseSqlite(_connection).Options;
        _db = new BudgetDbContext(options);
        _db.Database.Migrate();
        _repo = new BudgetRepository(_db);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private async Task<int> AnyCategoryAsync()
    {
        await _repo.SeedCategoriesAsync();
        return (await _repo.GetCategoriesAsync())[0].Id;
    }

    [Fact]
    public async Task AddRange_SavesAllInOneCall()
    {
        var cat = await AnyCategoryAsync();
        await _repo.AddRangeAsync(Enumerable.Range(1, 3).Select(i => new RecurringExpense
        {
            Label = "R" + i, CategoryId = cat, Amount = i, PeriodMonths = 1, Start = new YearMonth(2026, 1),
        }));
        Assert.Equal(3, (await _repo.LoadAsync()).Recurring.Count);
    }

    [Fact]
    public async Task LoadAsync_on_empty_database_returns_empty_lists()
    {
        var data = await _repo.LoadAsync();
        Assert.Empty(data.Recurring);
        Assert.Empty(data.Incomes);
        Assert.Empty(data.Exceptional);
        Assert.Empty(data.Actuals);
        Assert.Empty(data.Contributions);
    }

    [Fact]
    public async Task SeedCategoriesAsync_is_idempotent()
    {
        await _repo.SeedCategoriesAsync();
        await _repo.SeedCategoriesAsync();
        var cats = await _repo.GetCategoriesAsync();
        Assert.Equal(7, cats.Count);
        Assert.Contains(cats, c => c.Name == "Énergie");
    }

    [Fact]
    public async Task RecurringExpense_roundtrips_with_null_End_and_YearMonth()
    {
        var cat = await AnyCategoryAsync();
        await _repo.AddAsync(new RecurringExpense
        {
            Label = "Loyer", CategoryId = cat, Amount = 1234.56m, PeriodMonths = 3,
            Start = new YearMonth(2026, 3), End = null
        });
        var r = Assert.Single((await _repo.LoadAsync()).Recurring);
        Assert.Null(r.End);
        Assert.Equal(new YearMonth(2026, 3), r.Start);
        Assert.Equal(1234.56m, r.Amount);
        Assert.Equal(3, r.PeriodMonths);
    }

    [Fact]
    public async Task RecurringExpense_roundtrips_with_End()
    {
        var cat = await AnyCategoryAsync();
        await _repo.AddAsync(new RecurringExpense
        {
            Label = "X", CategoryId = cat, Amount = 10m, Start = new YearMonth(2026, 1), End = new YearMonth(2027, 12)
        });
        var r = Assert.Single((await _repo.LoadAsync()).Recurring);
        Assert.Equal(new YearMonth(2027, 12), r.End);
    }

    [Fact]
    public async Task Decimal_amounts_roundtrip_exactly_and_member_is_kept()
    {
        await _repo.AddAsync(new Income
        {
            Member = Member.B, Label = "Salaire", MonthlyAmount = 1234.56m, Start = new YearMonth(2026, 1)
        });
        await _repo.AddAsync(new Contribution
        {
            Member = Member.B, Month = new YearMonth(2026, 5), Planned = 999.99m, Actual = 0.01m
        });
        var data = await _repo.LoadAsync();
        var i = Assert.Single(data.Incomes);
        Assert.Equal(1234.56m, i.MonthlyAmount);
        Assert.Equal(Member.B, i.Member);
        var c = Assert.Single(data.Contributions);
        Assert.Equal(999.99m, c.Planned);
        Assert.Equal(0.01m, c.Actual);
        Assert.Equal(0.01m, c.Effective);
    }

    [Fact]
    public async Task Duplicate_CategoryActual_for_same_month_and_category_is_rejected()
    {
        var cat = await AnyCategoryAsync();
        await _repo.AddAsync(new CategoryActual { Month = new YearMonth(2026, 4), CategoryId = cat, Amount = 1m });
        await Assert.ThrowsAsync<DbUpdateException>(() =>
            _repo.AddAsync(new CategoryActual { Month = new YearMonth(2026, 4), CategoryId = cat, Amount = 2m }));
    }

    [Fact]
    public async Task Duplicate_Contribution_for_same_month_and_member_is_rejected()
    {
        await _repo.AddAsync(new Contribution { Member = Member.A, Month = new YearMonth(2026, 4), Planned = 1m });
        await Assert.ThrowsAsync<DbUpdateException>(() =>
            _repo.AddAsync(new Contribution { Member = Member.A, Month = new YearMonth(2026, 4), Planned = 2m }));
    }

    [Fact]
    public async Task Update_and_Delete_work()
    {
        var cat = await AnyCategoryAsync();
        await _repo.AddAsync(new ExceptionalExpense { Month = new YearMonth(2026, 6), Label = "Vélo", CategoryId = cat, Amount = 50m });
        var e = Assert.Single((await _repo.LoadAsync()).Exceptional);
        e.Amount = 75.5m;
        await _repo.UpdateAsync(e);
        Assert.Equal(75.5m, Assert.Single((await _repo.LoadAsync()).Exceptional).Amount);
        await _repo.DeleteAsync<ExceptionalExpense>(e.Id);
        Assert.Empty((await _repo.LoadAsync()).Exceptional);
    }

    [Fact]
    public async Task Deleting_a_category_in_use_is_rejected_and_keeps_the_expense()
    {
        var cat = await AnyCategoryAsync();
        await _repo.AddAsync(new RecurringExpense
        {
            Label = "Loyer", CategoryId = cat, Amount = 10m, Start = new YearMonth(2026, 1)
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => _repo.DeleteAsync<Category>(cat));
        Assert.Single((await _repo.LoadAsync()).Recurring);
    }

    [Fact]
    public async Task SetOpening_ReplacesExisting()
    {
        await _repo.SetOpeningAsync(Account.A, new YearMonth(2026, 1), 100m);
        await _repo.SetOpeningAsync(Account.A, new YearMonth(2026, 6), -50m);
        var openings = (await _repo.LoadAsync()).Openings!;
        var o = Assert.Single(openings);
        Assert.Equal(Account.A, o.Account);
        Assert.Equal(new YearMonth(2026, 6), o.Month);
        Assert.Equal(-50m, o.Balance);
    }

    [Fact]
    public async Task NewColumns_RoundTrip()
    {
        var cat = await AnyCategoryAsync();
        await _repo.AddAsync(new RecurringExpense
        {
            Label = "x", CategoryId = cat, Amount = 10m, Start = new YearMonth(2026, 1),
            Account = Account.B, IsHousehold = true
        });
        await _repo.AddAsync(new Contribution
        {
            Member = Member.A, Month = new YearMonth(2026, 1), Planned = 100m, Extra = 120m
        });
        var data = await _repo.LoadAsync();
        var r = Assert.Single(data.Recurring);
        Assert.Equal(Account.B, r.Account);
        Assert.True(r.IsHousehold);
        Assert.Equal(120m, Assert.Single(data.Contributions).Extra);
    }
}
