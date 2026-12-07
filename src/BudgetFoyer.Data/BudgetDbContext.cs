using BudgetFoyer.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace BudgetFoyer.Data;

public class BudgetDbContext(DbContextOptions<BudgetDbContext> options)
    : DbContext(options)
{
    public DbSet<Profile> Profiles => Set<Profile>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<RecurringExpense> RecurringExpenses => Set<RecurringExpense>();
    public DbSet<Income> Incomes => Set<Income>();
    public DbSet<Contribution> Contributions => Set<Contribution>();
    public DbSet<ExceptionalExpense> ExceptionalExpenses => Set<ExceptionalExpense>();
    public DbSet<CategoryActual> CategoryActuals => Set<CategoryActual>();
    public DbSet<AccountOpening> AccountOpenings => Set<AccountOpening>();

    private static readonly ValueConverter<YearMonth, string> YearMonthConverter =
        new(v => v.ToString(), s => YearMonth.Parse(s));

    private static readonly ValueConverter<YearMonth?, string?> NullableYearMonthConverter =
        new(v => v == null ? null : v.Value.ToString(), s => s == null ? null : YearMonth.Parse(s));

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Profile>(e =>
        {
            e.Property(x => x.Member).HasConversion<int>();
            e.Property(x => x.DisplayName).IsRequired().HasMaxLength(50);
            e.HasIndex(x => x.Member).IsUnique();
        });

        b.Entity<Category>(e =>
        {
            e.Property(x => x.Name).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
        });

        b.Entity<RecurringExpense>(e =>
        {
            e.Ignore(x => x.MonthlyEquivalent);
            e.Ignore(x => x.CountsForHousehold);
            e.Property(x => x.Account).HasConversion<int>();
            e.Property(x => x.Start).HasConversion(YearMonthConverter);
            e.Property(x => x.End).HasConversion(NullableYearMonthConverter);
            e.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Income>(e =>
        {
            e.Property(x => x.Member).HasConversion<int>();
            e.Property(x => x.Start).HasConversion(YearMonthConverter);
            e.Property(x => x.End).HasConversion(NullableYearMonthConverter);
        });

        b.Entity<Contribution>(e =>
        {
            e.Ignore(x => x.Effective);
            e.Property(x => x.Member).HasConversion<int>();
            e.Property(x => x.Month).HasConversion(YearMonthConverter);
            e.HasIndex(x => new { x.Month, x.Member }).IsUnique();
        });

        b.Entity<ExceptionalExpense>(e =>
        {
            e.Ignore(x => x.CountsForHousehold);
            e.Property(x => x.Account).HasConversion<int>();
            e.Property(x => x.Month).HasConversion(YearMonthConverter);
            e.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<AccountOpening>(e =>
        {
            e.Property(x => x.Account).HasConversion<int>();
            e.Property(x => x.Month).HasConversion(YearMonthConverter);
            e.HasIndex(x => x.Account).IsUnique();
        });

        b.Entity<CategoryActual>(e =>
        {
            e.Property(x => x.Month).HasConversion(YearMonthConverter);
            e.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.Month, x.CategoryId }).IsUnique();
        });
    }
}
