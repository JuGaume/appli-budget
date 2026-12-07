using BudgetFoyer.Core;
using Microsoft.EntityFrameworkCore;

namespace BudgetFoyer.Data;

public class BudgetRepository(BudgetDbContext db)
{
    public static readonly string[] DefaultCategories =
        ["Prêt immobilier", "Nounou", "Courses", "Énergie", "Assurances", "Loisirs", "Autre"];

    public async Task<BudgetData> LoadAsync() => new(
        await db.RecurringExpenses.AsNoTracking().ToListAsync(),
        await db.Incomes.AsNoTracking().ToListAsync(),
        await db.ExceptionalExpenses.AsNoTracking().ToListAsync(),
        await db.CategoryActuals.AsNoTracking().ToListAsync(),
        await db.Contributions.AsNoTracking().ToListAsync(),
        await db.AccountOpenings.AsNoTracking().ToListAsync());

    public async Task<IReadOnlyList<Category>> GetCategoriesAsync() =>
        await db.Categories.AsNoTracking().OrderBy(c => c.Id).ToListAsync();

    public async Task<IReadOnlyList<Profile>> GetProfilesAsync() =>
        await db.Profiles.AsNoTracking().OrderBy(p => p.Member).ToListAsync();

    /// <summary>Creates or renames both profiles (A and B) in one save.</summary>
    public async Task SaveProfilesAsync(string nameA, string nameB)
    {
        var existing = await db.Profiles.ToListAsync();
        foreach (var (member, name) in new[] { (Member.A, nameA), (Member.B, nameB) })
        {
            var profile = existing.FirstOrDefault(p => p.Member == member);
            if (profile is null) db.Profiles.Add(new Profile { Member = member, DisplayName = name });
            else profile.DisplayName = name;
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    /// <summary>Upserts the single opening-balance row of an account.</summary>
    public async Task SetOpeningAsync(Account account, YearMonth month, decimal balance)
    {
        var row = await db.AccountOpenings.FirstOrDefaultAsync(o => o.Account == account);
        if (row is null) db.AccountOpenings.Add(new AccountOpening { Account = account, Month = month, Balance = balance });
        else { row.Month = month; row.Balance = balance; }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    public async Task SeedCategoriesAsync()
    {
        var existing = await db.Categories.Select(c => c.Name).ToListAsync();
        var missing = DefaultCategories.Where(n => !existing.Contains(n)).ToList();
        if (missing.Count == 0) return;
        db.Categories.AddRange(missing.Select(n => new Category { Name = n }));
        await db.SaveChangesAsync();
    }

    // Works for Category, RecurringExpense, Income, Contribution, ExceptionalExpense, CategoryActual.
    public async Task AddAsync<T>(T entity) where T : class
    {
        db.Set<T>().Add(entity);
        try { await db.SaveChangesAsync(); }
        finally { db.Entry(entity).State = EntityState.Detached; }
    }

    /// <summary>Adds all items in a single SaveChanges (one transaction).</summary>
    public async Task AddRangeAsync(IEnumerable<RecurringExpense> items)
    {
        db.RecurringExpenses.AddRange(items);
        try { await db.SaveChangesAsync(); }
        finally { db.ChangeTracker.Clear(); }
    }

    public async Task UpdateAsync<T>(T entity) where T : class
    {
        db.Set<T>().Update(entity);
        try { await db.SaveChangesAsync(); }
        finally { db.Entry(entity).State = EntityState.Detached; }
    }

    public async Task DeleteAsync<T>(int id) where T : class
    {
        var entity = await db.Set<T>().FindAsync(id);
        if (entity is null) return;
        db.Set<T>().Remove(entity);
        await db.SaveChangesAsync();
    }
}
