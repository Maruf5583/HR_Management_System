using Hrms.Leave.Contracts;
using Hrms.Shared.Abstractions;
using Hrms.Shared.Constants;
using Hrms.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hrms.Web.Areas.Leave.Controllers;

[Area("Leave")]
[Authorize]
public class DocumentsController : Controller
{
    private readonly ILeaveQuery _leaveQuery;
    private readonly LeaveDocumentStore _store;
    private readonly ICurrentUser _currentUser;

    public DocumentsController(ILeaveQuery leaveQuery, LeaveDocumentStore store, ICurrentUser currentUser)
    {
        _leaveQuery = leaveQuery;
        _store = store;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<IActionResult> Download(Guid id)
    {
        var document = await _leaveQuery.GetDocumentAsync(id);
        if (document == null)
        {
            return NotFound();
        }

        // The owner, or someone whose job is to see other people's leave.
        var allowed = document.EmployeeId == _currentUser.EmployeeId ||
                      _currentUser.HasPermission(Permissions.Leave.ViewAll) ||
                      _currentUser.HasPermission(Permissions.Leave.Approve) ||
                      _currentUser.HasPermission(Permissions.Leave.Manage);
        if (!allowed)
        {
            return Forbid();
        }

        var file = _store.Find(document.AttachmentKey);
        if (file == null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-store";
        return PhysicalFile(file.Value.Path, file.Value.ContentType, "leave-document" + Path.GetExtension(document.AttachmentKey));
    }
}
