using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace BudgetFoyer.Web;

/// <summary>Shared validation for the two profile first names (Setup and Profils pages).</summary>
public static class ProfileNames
{
    public const int MaxLength = 50;

    /// <summary>Trims both names, validates them (required, max length, different) and reports errors on <paramref name="modelState"/>.</summary>
    public static bool Validate(ModelStateDictionary modelState, string? rawA, string? rawB, out string nameA, out string nameB)
    {
        nameA = (rawA ?? "").Trim();
        nameB = (rawB ?? "").Trim();
        var valid = true;

        valid &= CheckOne(modelState, "NameA", nameA, "Le prénom du profil A");
        valid &= CheckOne(modelState, "NameB", nameB, "Le prénom du profil B");
        if (valid && string.Equals(nameA, nameB, StringComparison.OrdinalIgnoreCase))
        {
            modelState.AddModelError("NameB", "Les deux prénoms doivent être différents.");
            valid = false;
        }
        return valid;
    }

    private static bool CheckOne(ModelStateDictionary modelState, string key, string value, string label)
    {
        if (value.Length == 0)
            modelState.AddModelError(key, $"{label} est obligatoire.");
        else if (value.Length > MaxLength)
            modelState.AddModelError(key, $"{label} ne doit pas dépasser {MaxLength} caractères.");
        else
            return true;
        return false;
    }
}
