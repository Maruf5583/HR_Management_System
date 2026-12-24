using Hrms.Assets.Domain.Enums;
using Hrms.Employees.Domain.Enums;
using Hrms.Leave.Domain.Enums;
using Hrms.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Hrms.Web.Infrastructure;

/// <summary>Counts of items waiting in the Approvals section, read once per request.</summary>
public class PendingApprovals
{
    private readonly HrmsDbContext _context;
    private readonly ILogger<PendingApprovals> _logger;
    private readonly Dictionary<NavBadge, int> _counts = new();

    public PendingApprovals(HrmsDbContext context, ILogger<PendingApprovals> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<int> CountAsync(NavBadge badge)
    {
        if (badge == NavBadge.None) return 0;
        if (_counts.TryGetValue(badge, out var cached)) return cached;

        var count = 0;
        try
        {
            count = badge switch
            {
                NavBadge.LeaveRequests => await _context.LeaveRecords.CountAsync(x => x.Status == LeaveRecordStatus.Pending),
                NavBadge.AttendanceRequests => await _context.AttendanceRequests.CountAsync(x => x.Status == Hrms.Attendance.Domain.Enums.AttendanceRequestStatus.Pending),
                NavBadge.BankDetails => await _context.EmployeeBankDetails.CountAsync(x => x.Status == BankDetailStatus.Pending),
                NavBadge.AssetRequests => await _context.AssetRequests.CountAsync(x => x.Status == AssetRequestStatus.Pending),
                _ => 0
            };
        }
        catch (Exception ex)
        {
            // A badge must never take the page down
            _logger.LogWarning(ex, "Could not count pending {Badge}.", badge);
        }

        return _counts[badge] = count;
    }
}
