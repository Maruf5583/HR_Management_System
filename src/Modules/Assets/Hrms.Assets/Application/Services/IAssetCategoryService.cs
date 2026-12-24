using Hrms.Assets.Application.Models;
using Hrms.Shared.Primitives;

namespace Hrms.Assets.Application.Services;

public interface IAssetCategoryService
{
    Task<IReadOnlyList<AssetCategoryDto>> GetAllAsync(CancellationToken ct = default);
    Task<Result> CreateAsync(string? name, bool requiresSerialNumber, CancellationToken ct = default);
    Task<Result> UpdateAsync(Guid categoryId, string? name, bool requiresSerialNumber, CancellationToken ct = default);
    Task<Result> DeleteAsync(Guid categoryId, CancellationToken ct = default);
}
