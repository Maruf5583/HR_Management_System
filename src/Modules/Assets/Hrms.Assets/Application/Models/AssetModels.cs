using Hrms.Assets.Domain.Enums;

namespace Hrms.Assets.Application.Models;

public record CreateAssetCommand(
    string AssetTag,
    string Name,
    string Category,
    string? SerialNumber,
    DateOnly? PurchaseDate,
    AssetCondition Condition,
    string? Notes);

public record UpdateAssetCommand(
    Guid AssetId,
    string Name,
    string Category,
    string? SerialNumber,
    DateOnly? PurchaseDate,
    AssetCondition Condition,
    AssetStatus Status,
    string? Notes,
    byte[] RowVersion);

public record AssignAssetCommand(
    Guid AssetId,
    Guid EmployeeId,
    DateTime AssignedAtUtc,
    string? Note);

public record ReturnAssetCommand(
    Guid AssetId,
    DateTime ReturnedAtUtc,
    AssetCondition ReturnedCondition,
    AssetStatus TargetStatus,
    string? Note);

public class AssetListItemDto
{
    public Guid AssetId { get; set; }
    public string AssetTag { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string? SerialNumber { get; set; }
    public AssetCondition Condition { get; set; }
    public AssetStatus Status { get; set; }
    public Guid? CurrentEmployeeId { get; set; }
    public string? CurrentEmployeeName { get; set; }
    public string? CurrentEmployeeCode { get; set; }
    public DateTime? AssignedAtUtc { get; set; }
}

public class AssetDetailsDto
{
    public Guid AssetId { get; set; }
    public string AssetTag { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string? SerialNumber { get; set; }
    public DateOnly? PurchaseDate { get; set; }
    public AssetCondition Condition { get; set; }
    public AssetStatus Status { get; set; }
    public string? Notes { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public DateTime CreatedAtUtc { get; set; }

    // Current Assignment if assigned
    public Guid? CurrentAssignmentId { get; set; }
    public Guid? CurrentEmployeeId { get; set; }
    public string? CurrentEmployeeName { get; set; }
    public string? CurrentEmployeeCode { get; set; }
    public string? CurrentEmployeeDepartment { get; set; }
    public DateTime? CurrentAssignedAtUtc { get; set; }
    public string? CurrentAssignmentNote { get; set; }
}

public class AssetAssignmentHistoryDto
{
    public Guid AssetAssignmentId { get; set; }
    public Guid EmployeeId { get; set; }
    public string EmployeeName { get; set; } = string.Empty;
    public string EmployeeCode { get; set; } = string.Empty;
    public string DepartmentName { get; set; } = string.Empty;
    public DateTime AssignedAtUtc { get; set; }
    public DateTime? ReturnedAtUtc { get; set; }
    public string? Note { get; set; }
    public bool IsCurrentlyHeld => ReturnedAtUtc == null;
}

public class MyAssetDto
{
    public Guid AssetId { get; set; }
    public string AssetTag { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string? SerialNumber { get; set; }
    public AssetCondition Condition { get; set; }
    public DateTime AssignedAtUtc { get; set; }
    public string? Note { get; set; }
}


public record CreateAssetRequestCommand(
    Guid AssetId,
    Guid EmployeeId,
    string IssueType,
    string Description);

public record ResolveAssetRequestCommand(
    Guid RequestId,
    AssetRequestStatus Status,
    string? AdminNotes,
    Guid AdminUserId);

public class AssetRequestDto
{
    public Guid RequestId { get; set; }
    public Guid AssetId { get; set; }
    public string AssetTag { get; set; } = string.Empty;
    public string AssetName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public Guid EmployeeId { get; set; }
    public string EmployeeName { get; set; } = string.Empty;
    public string EmployeeCode { get; set; } = string.Empty;
    public string? EmployeeDepartment { get; set; }
    public string IssueType { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public AssetRequestStatus Status { get; set; }
    public string? AdminNotes { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? ResolvedAtUtc { get; set; }
}

public class AssetDashboardMetricsDto
{
    public int TotalAssets { get; set; }
    public int AssignedAssets { get; set; }
    public int AvailableAssets { get; set; }
    public int InRepairAssets { get; set; }
    public int RetiredAssets { get; set; }
    public int PendingRequestsCount { get; set; }
    public List<AssetCategorySummaryDto> CategorySummaries { get; set; } = new();
    public Dictionary<AssetCondition, int> ConditionCounts { get; set; } = new();
    public List<AssetRequestDto> RecentRequests { get; set; } = new();
    public List<AssetListItemDto> RecentAssignments { get; set; } = new();
}

public record AssetCategoryDto(Guid AssetCategoryId, string Name, bool RequiresSerialNumber, int AssetCount);

public record AssetSerialDto(Guid AssetId, string AssetTag, string? SerialNumber, AssetStatus Status);

/// <summary>Stock of one category: how many units there are and which serial numbers they are.</summary>
public record AssetCategorySummaryDto(string Name, IReadOnlyList<AssetSerialDto> Units)
{
    public int Total => Units.Count;
    public int Available => Units.Count(u => u.Status == AssetStatus.Available);
    public int Assigned => Units.Count(u => u.Status == AssetStatus.Assigned);
    public int InRepair => Units.Count(u => u.Status == AssetStatus.InRepair);
    public int Retired => Units.Count(u => u.Status == AssetStatus.Retired);
    public int SerialCount => Units.Count(u => !string.IsNullOrEmpty(u.SerialNumber));
}
