namespace Hrms.Employees.Contracts;

public record EmployeeBasicDto(
    Guid EmployeeId,
    string EmployeeCode,
    string FirstName,
    string LastName,
    string? Email,
    string Status,
    DateOnly JoinDate,
    DateOnly? ExitDate,
    Guid DepartmentId,
    decimal GradeSalary,
    string? PhotoKey = null
)
{
    public string FullName => $"{FirstName} {LastName}".Trim();
}

public record EmployeeLookupDto(
    Guid EmployeeId,
    string EmployeeCode,
    string FullName,
    string? Email,
    DateOnly? JoinDate = null
);

public interface IEmployeeLookup
{
    Task<bool> ExistsAsync(Guid employeeId, CancellationToken cancellationToken = default);
    Task<EmployeeBasicDto?> GetBasicInfoAsync(Guid employeeId, CancellationToken cancellationToken = default);
    Task<string?> GetPhotoKeyAsync(Guid employeeId, CancellationToken cancellationToken = default);
    Task<string?> GetPhotoKeyForUserAsync(Guid? employeeId, string? email, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EmployeeLookupDto>> GetActiveEmployeesDropdownAsync(CancellationToken cancellationToken = default);

    /// <summary>Everyone, including people who have left: for naming rows in history lists.</summary>
    Task<IReadOnlyList<EmployeeLookupDto>> GetAllEmployeesAsync(CancellationToken cancellationToken = default);
}
