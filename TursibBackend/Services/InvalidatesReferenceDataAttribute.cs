using Microsoft.AspNetCore.Mvc.Filters;

namespace TursibBackend.Services;

/// <summary>
/// Marks an action that changes routes, stations or their order: once it has run without
/// throwing, every cached route/station/shape/schedule/routing entry is evicted, so public
/// endpoints show the edit immediately instead of after the 30 min TTL.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class InvalidatesReferenceDataAttribute : ActionFilterAttribute
{
    public override void OnActionExecuted(ActionExecutedContext context)
    {
        if (context.Exception is null || context.ExceptionHandled)
            context.HttpContext.RequestServices.GetRequiredService<ReferenceDataCache>().Invalidate();
    }
}
