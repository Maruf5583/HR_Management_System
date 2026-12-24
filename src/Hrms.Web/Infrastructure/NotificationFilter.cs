using Hrms.Identity.Domain.Enums;
using Hrms.Notifications.Contracts;
using Hrms.Persistence;
using Hrms.Shared.Abstractions;
using Hrms.Shared.Constants;
using Hrms.Web.Areas.Assets.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;

namespace Hrms.Web.Infrastructure;

/// <summary>
/// Sends a notification after a workflow action succeeded. Controllers signal success
/// with TempData["SuccessMessage"], so nothing is sent for a rejected or failed request.
/// Attendance correction reviews send their own notification from the command handler.
/// </summary>
public class NotificationFilter : IAsyncActionFilter
{
    private readonly HrmsDbContext _context;
    private readonly INotificationSender _sender;
    private readonly ICurrentUser _currentUser;
    private readonly ITempDataDictionaryFactory _tempData;
    private readonly ILogger<NotificationFilter> _logger;

    public NotificationFilter(HrmsDbContext context, INotificationSender sender, ICurrentUser currentUser,
        ITempDataDictionaryFactory tempData, ILogger<NotificationFilter> logger)
    {
        _context = context;
        _sender = sender;
        _currentUser = currentUser;
        _tempData = tempData;
        _logger = logger;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!HttpMethods.IsPost(context.HttpContext.Request.Method))
        {
            await next();
            return;
        }

        // Drop a message an earlier page never displayed, so only this action's outcome counts
        var tempData = _tempData.GetTempData(context.HttpContext);
        tempData.Remove("SuccessMessage");

        var executed = await next();

        if (executed.Exception != null || !tempData.ContainsKey("SuccessMessage")) return;

        var route = context.RouteData.Values;
        var key = $"{route["area"]}/{route["controller"]}/{route["action"]}";

        try
        {
            await DispatchAsync(key, context.ActionArguments);
        }
        catch (Exception ex)
        {
            // The action already succeeded; a lost notification must not turn it into an error
            _logger.LogWarning(ex, "Notification for {Action} was not sent.", key);
        }
    }

    private async Task DispatchAsync(string key, IDictionary<string, object?> args)
    {
        Guid Arg(string name) => args.TryGetValue(name, out var value) && value is Guid id ? id : Guid.Empty;

        switch (key)
        {
            case "Leave/MyLeave/Apply":
                await NotifyApproversAsync(Permissions.Leave.Approve, "New leave request", "A leave request is waiting for review.", "/Leave/Approvals");
                break;

            case "Attendance/MyAttendance/SubmitCorrection":
                await NotifyApproversAsync(Permissions.Attendance.Manage, "Attendance correction", "An attendance correction is waiting for review.", "/Attendance/Approvals");
                break;

            case "Employees/BankDetails/Submit":
                await NotifyApproversAsync(Permissions.Employees.Manage, "Bank details submitted", "Bank details are waiting for verification.", "/Employees/BankApprovals");
                break;

            case "Assets/Assets/ReportIssue":
                await NotifyApproversAsync(Permissions.Assets.Manage, "Asset request", "An employee reported an asset issue.", "/Assets/Assets/Requests");
                break;

            case "Leave/Approvals/Approve":
            case "Leave/Approvals/Reject":
            {
                var recordId = Arg("id");
                var record = await _context.LeaveRecords.AsNoTracking().Where(x => x.LeaveRecordId == recordId)
                    .Select(x => new { x.EmployeeId, x.StartDate, x.EndDate }).FirstOrDefaultAsync();
                if (record == null) return;
                var verb = key.EndsWith("Approve") ? "approved" : "rejected";
                await NotifyEmployeeAsync(record.EmployeeId, $"Leave {verb}",
                    $"Your leave from {record.StartDate:dd MMM} to {record.EndDate:dd MMM} was {verb}.", "/Leave/MyLeave");
                break;
            }

            case "Employees/BankApprovals/Approve":
            case "Employees/BankApprovals/Reject":
            {
                var detailId = Arg("id");
                var employeeId = await _context.EmployeeBankDetails.AsNoTracking()
                    .Where(x => x.EmployeeBankDetailId == detailId).Select(x => x.EmployeeId).FirstOrDefaultAsync();
                var verb = key.EndsWith("Approve") ? "approved" : "rejected";
                await NotifyEmployeeAsync(employeeId, $"Bank details {verb}", $"Your bank details were {verb}.", "/Employees/Employees/MyProfile");
                break;
            }

            case "Assets/Assets/ResolveRequest":
            {
                var requestId = Arg("requestId");
                var request = await _context.AssetRequests.AsNoTracking().Where(x => x.RequestId == requestId)
                    .Select(x => new { x.EmployeeId, x.Status }).FirstOrDefaultAsync();
                if (request == null) return;
                await NotifyEmployeeAsync(request.EmployeeId, "Asset request updated", $"Your asset request is now {request.Status}.", "/Assets/Assets/My");
                break;
            }

            case "Assets/Assets/Assign":
                if (args.TryGetValue("model", out var value) && value is AssignAssetViewModel model)
                {
                    await NotifyEmployeeAsync((Guid?)model.EmployeeId ?? Guid.Empty, "Asset assigned", "A company asset was assigned to you.", "/Assets/Assets/My");
                }
                break;
        }
    }

    private async Task NotifyApproversAsync(string permission, string title, string message, string link)
    {
        var userIds = await (from claim in _context.RoleClaims
                             join userRole in _context.UserRoles on claim.RoleId equals userRole.RoleId
                             join user in _context.Users on userRole.UserId equals user.Id
                             where claim.ClaimType == "permission" && claim.ClaimValue == permission
                                   && user.Status == UserStatus.Active
                             select user.Id).Distinct().ToListAsync();

        foreach (var userId in userIds.Where(id => id != _currentUser.UserId))
        {
            await _sender.SendAsync(userId, title, message, link);
        }
    }

    private async Task NotifyEmployeeAsync(Guid employeeId, string title, string message, string link)
    {
        if (employeeId == Guid.Empty) return;

        var userId = await _context.Users.Where(u => u.EmployeeId == employeeId && u.Status == UserStatus.Active)
            .Select(u => (Guid?)u.Id).FirstOrDefaultAsync();

        if (userId.HasValue && userId != _currentUser.UserId)
        {
            await _sender.SendAsync(userId.Value, title, message, link);
        }
    }
}
