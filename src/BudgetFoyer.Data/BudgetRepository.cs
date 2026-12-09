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

    /// <summary>Creates the default categories only on an empty table, so user renames and deletions stick.</summary>
    public async Task SeedCategoriesAsync()
    {
        if (await db.Categories.AnyAsync()) return;
        db.Categories.AddRange(DefaultCategories.Select(n => new Category { Name = n }));
        await db.SaveChangesAsync();
    }

    /// <summary>Number of recurring expenses, exceptional expenses and actuals using the category.</summary>
    public async Task<int> CategoryUsageAsync(int id) =>
        await db.RecurringExpenses.CountAsync(x => x.CategoryId == id)
        + await db.ExceptionalExpenses.CountAsync(x => x.CategoryId == id)
        + await db.CategoryActuals.CountAsync(x => x.CategoryId == id);

    public async Task RenameCategoryAsync(int id, string name)
    {
        var cat = await db.Categories.FindAsync(id);
        if (cat is null) return;
        cat.Name = name;
        try { await db.SaveChangesAsync(); }
        finally { db.ChangeTracker.Clear(); }
    }

    /// <summary>
    /// Deletes a category. When <paramref name="moveTo"/> is given, its expenses and actuals are moved there
    /// first (actuals of the same month are added together), all in one transaction.
    /// </summary>
    public async Task DeleteCategoryAsync(int id, int? moveTo)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            if (moveTo is { } to && to != id)
            {
                foreach (var r in await db.RecurringExpenses.Where(x => x.CategoryId == id).ToListAsync()) r.CategoryId = to;
                foreach (var e in await db.ExceptionalExpenses.Where(x => x.CategoryId == id).ToListAsync()) e.CategoryId = to;
                var targetActuals = await db.CategoryActuals.Where(x => x.CategoryId == to).ToListAsync();
                foreach (var a in await db.CategoryActuals.Where(x => x.CategoryId == id).ToListAsync())
                {
                    var same = targetActuals.FirstOrDefault(t => t.Month == a.Month);
                    if (same is null) a.CategoryId = to;
                    else { same.Amount += a.Amount; db.CategoryActuals.Remove(a); }
                }
                await db.SaveChangesAsync();
            }
            var cat = await db.Categories.FindAsync(id);
            if (cat is not null) { db.Categories.Remove(cat); await db.SaveChangesAsync(); }
            await tx.CommitAsync();
        }
        finally { db.ChangeTracker.Clear(); }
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
