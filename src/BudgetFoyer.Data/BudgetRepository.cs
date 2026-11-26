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
        await db.Contributions.AsNoTracking().ToListAsync());

    public async Task<IReadOnlyList<Category>> GetCategoriesAsync() =>
        await db.Categories.AsNoTracking().OrderBy(c => c.Id).ToListAsync();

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
