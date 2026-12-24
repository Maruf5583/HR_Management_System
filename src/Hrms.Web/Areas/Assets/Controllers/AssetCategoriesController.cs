using Hrms.Assets.Application.Services;
using Hrms.Shared.Constants;
using Hrms.Shared.Primitives;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hrms.Web.Areas.Assets.Controllers;

[Area("Assets")]
[Authorize(Policy = Permissions.Assets.Manage)]
public class AssetCategoriesController : Controller
{
    private readonly IAssetCategoryService _categories;

    public AssetCategoriesController(IAssetCategoryService categories)
    {
        _categories = categories;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        return View(await _categories.GetAllAsync());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string? name, bool requiresSerialNumber)
    {
        return Done(await _categories.CreateAsync(name, requiresSerialNumber), "Category added.");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, string? name, bool requiresSerialNumber)
    {
        return Done(await _categories.UpdateAsync(id, name, requiresSerialNumber), "Category saved.");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        return Done(await _categories.DeleteAsync(id), "Category deleted.");
    }

    private IActionResult Done(Result result, string success)
    {
        TempData[result.IsSuccess ? "SuccessMessage" : "ErrorMessage"] = result.IsSuccess ? success : result.Error.Message;
        return RedirectToAction(nameof(Index));
    }
}
