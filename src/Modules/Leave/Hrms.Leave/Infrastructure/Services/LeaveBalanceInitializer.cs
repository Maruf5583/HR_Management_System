using Hrms.Leave.Application.Abstractions;
using Hrms.Leave.Application.Services;
using Hrms.Leave.Contracts;
using Hrms.Shared.Abstractions;

namespace Hrms.Leave.Infrastructure.Services;

public class LeaveBalanceInitializer : ILeaveBalanceInitializer
{
    private readonly ILeaveDbContext _context;
    private readonly ILeaveTypeRepository _types;
    private readonly ILeaveYearHelper _yearHelper;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public LeaveBalanceInitializer(
        ILeaveDbContext context,
        ILeaveTypeRepository types,
        ILeaveYearHelper yearHelper,
        ICurrentUser currentUser,
        IClock clock)
    {
        _context = context;
        _types = types;
        _yearHelper = yearHelper;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task EnsureBalancesAsync(Guid employeeId, CancellationToken cancellationToken = default)
    {
        var year = await _yearHelper.GetLeaveYearAsync(_clock.TodayLocal, cancellationToken);
        foreach (var type in await _types.GetAllAsync(activeOnly: true, cancellationToken))
        {
            await _yearHelper.GetOrCreateBalanceAsync(employeeId, type.LeaveTypeId, year, _currentUser.UserId, cancellationToken);
        }

        await _context.SaveChangesAsync(cancellationToken);
    }
}
