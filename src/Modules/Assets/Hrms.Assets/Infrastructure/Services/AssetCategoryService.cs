using System.Text.RegularExpressions;
using Hrms.Assets.Application.Abstractions;
using Hrms.Assets.Application.Models;
using Hrms.Assets.Application.Services;
using Hrms.Assets.Domain.Entities;
using Hrms.Shared.Primitives;
using Microsoft.EntityFrameworkCore;

namespace Hrms.Assets.Infrastructure.Services;

public partial class AssetCategoryService : IAssetCategoryService
{
    private const int MaxNameLength = 30; // the width of Assets.Category

    private readonly IAssetsDbContext _dbContext;

    public AssetCategoryService(IAssetsDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    // Letters in any language, digits and a little punctuation. No quotes or angle brackets:
    // category names are shown inside page scripts.
    [GeneratedRegex(@"^[\p{L}\p{M}\p{N} _\-/&().]+$")]
    private static partial Regex AllowedName();

    public async Task<IReadOnlyList<AssetCategoryDto>> GetAllAsync(CancellationToken ct = default)
    {
        return await _dbContext.AssetCategories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new AssetCategoryDto(
                c.AssetCategoryId,
                c.Name,
                c.RequiresSerialNumber,
                _dbContext.Assets.Count(a => a.Category == c.Name)))
            .ToListAsync(ct);
    }

    public async Task<Result> CreateAsync(string? name, bool requiresSerialNumber, CancellationToken ct = default)
    {
        var checkedName = await CheckNameAsync(name, null, ct);
        if (checkedName.IsFailure) return Result.Failure(checkedName.Error);

        _dbContext.AssetCategories.Add(new AssetCategory
        {
            AssetCategoryId = Guid.NewGuid(),
            Name = checkedName.Value,
            RequiresSerialNumber = requiresSerialNumber
        });
        await _dbContext.SaveChangesAsync(ct);

        return Result.Success();
    }

    public async Task<Result> UpdateAsync(Guid categoryId, string? name, bool requiresSerialNumber, CancellationToken ct = default)
    {
        var category = await _dbContext.AssetCategories.FirstOrDefaultAsync(c => c.AssetCategoryId == categoryId, ct);
        if (category == null) return Result.Failure(new Error("AssetCategory.NotFound", "Category not found."));

        var checkedName = await CheckNameAsync(name, categoryId, ct);
        if (checkedName.IsFailure) return Result.Failure(checkedName.Error);

        // The database cascades a rename to the assets of this category
        category.Name = checkedName.Value;
        category.RequiresSerialNumber = requiresSerialNumber;
        await _dbContext.SaveChangesAsync(ct);

        return Result.Success();
    }

    public async Task<Result> DeleteAsync(Guid categoryId, CancellationToken ct = default)
    {
        var category = await _dbContext.AssetCategories.FirstOrDefaultAsync(c => c.AssetCategoryId == categoryId, ct);
        if (category == null) return Result.Failure(new Error("AssetCategory.NotFound", "Category not found."));

        var used = await _dbContext.Assets.CountAsync(a => a.Category == category.Name, ct);
        if (used > 0)
        {
            return Result.Failure(new Error("AssetCategory.InUse",
                $"'{category.Name}' has {used} asset(s). Move them to another category before deleting it."));
        }

        _dbContext.AssetCategories.Remove(category);
        await _dbContext.SaveChangesAsync(ct);

        return Result.Success();
    }

    private async Task<Result<string>> CheckNameAsync(string? name, Guid? excludeId, CancellationToken ct)
    {
        var trimmed = name?.Trim() ?? string.Empty;

        if (trimmed.Length == 0)
            return Result.Failure<string>(new Error("AssetCategory.NameRequired", "Category name is required."));
        if (trimmed.Length > MaxNameLength)
            return Result.Failure<string>(new Error("AssetCategory.NameTooLong", $"Category name cannot exceed {MaxNameLength} characters."));
        if (!AllowedName().IsMatch(trimmed))
            return Result.Failure<string>(new Error("AssetCategory.NameInvalid", "Use letters, numbers, spaces and - _ / & ( ) . only."));

        var taken = await _dbContext.AssetCategories
            .AnyAsync(c => c.Name == trimmed && (excludeId == null || c.AssetCategoryId != excludeId), ct);
        if (taken)
            return Result.Failure<string>(new Error("AssetCategory.Duplicate", $"Category '{trimmed}' already exists."));

        return Result.Success(trimmed);
    }
}
