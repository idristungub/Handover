using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace Handover.Web.Support;

/// <summary>When a change breaks a rule, goes back to the details page and shows why. When something does not exist, answers 404.</summary>
public class RuleFilter(ITempDataDictionaryFactory tempData) : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is KeyNotFoundException)
        {
            context.Result = new NotFoundResult();
            context.ExceptionHandled = true;
        }
        else if (context.Exception is RuleException rule && context.RouteData.Values["id"] is { } id)
        {
            tempData.GetTempData(context.HttpContext)["Error"] = rule.Message;
            context.Result = new RedirectToActionResult("Details", null, new { id });
            context.ExceptionHandled = true;
        }
    }
}
