using Hrms.Shared.Primitives;

namespace Hrms.Assets.Domain.Entities;

/// <summary>A kind of equipment (Laptop, Router, ...). Assets refer to it by name.</summary>
public class AssetCategory : AuditableEntity
{
    public Guid AssetCategoryId { get; set; }
    public string Name { get; set; } = string.Empty;

    /// <summary>Items of this kind are tracked one by one by their serial number.</summary>
    public bool RequiresSerialNumber { get; set; }
}
