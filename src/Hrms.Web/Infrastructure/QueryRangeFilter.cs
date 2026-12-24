using Microsoft.AspNetCore.Mvc.Filters;

namespace Hrms.Web.Infrastructure;

/// <summary>Keeps paging and calendar query values in range, so "?page=0" or "?month=13" cannot crash a page.</summary>
public class QueryRangeFilter : IActionFilter
{
    public void OnActionExecuting(ActionExecutingContext context)
    {
        if (!HttpMethods.IsGet(context.HttpContext.Request.Method))
        {
            return;
        }

        foreach (var (name, value) in context.ActionArguments.ToList())
        {
            if (value is not int number)
            {
                continue;
            }

            switch (name.ToLowerInvariant())
            {
                case "page" or "pagenumber":
                    context.ActionArguments[name] = Math.Clamp(number, 1, 100_000);
                    break;
                case "month" when number is < 1 or > 12:
                    context.ActionArguments[name] = null;
                    break;
                case "year" when number is < 2000 or > 2100:
                    context.ActionArguments[name] = null;
                    break;
            }
        }
    }

    public void OnActionExecuted(ActionExecutedContext context)
    {
    }
}
