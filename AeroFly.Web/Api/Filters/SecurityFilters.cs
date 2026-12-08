using Hangfire.Dashboard;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace AeroFly.Web.Api.Filters;

public sealed class ValidateCookieCsrfFilter : IAsyncActionFilter
{
    private static readonly HashSet<string> SafeMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        HttpMethods.Get, HttpMethods.Head, HttpMethods.Options, HttpMethods.Trace
    };

    private readonly IAntiforgery _antiforgery;
    private readonly ILogger<ValidateCookieCsrfFilter> _logger;

    public ValidateCookieCsrfFilter(IAntiforgery antiforgery, ILogger<ValidateCookieCsrfFilter> logger)
    {
        _antiforgery = antiforgery;
        _logger = logger;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var httpContext = context.HttpContext;

        if (SafeMethods.Contains(httpContext.Request.Method))
        {
            await next();
            return;
        }

        // Endpoints decorated with [IgnoreAntiforgeryToken] (e.g., Stripe webhooks) skip CSRF check
        var endpoint = httpContext.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<IgnoreAntiforgeryTokenAttribute>() != null)
        {
            await next();
            return;
        }

        // JWT Bearer requests are stateless and not vulnerable to cookie CSRF
        var authHeader = httpContext.Request.Headers.Authorization.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(authHeader) &&
            authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            await next();
            return;
        }

        // Enforce CSRF when authenticating via Cookie (or when cookie login/csrf endpoints run in cookie mode)
        var hasAuthCookie = httpContext.Request.Cookies.ContainsKey("__Host-AeroFly.Auth");
        var isAuthenticated = httpContext.User.Identity?.IsAuthenticated == true;

        if (hasAuthCookie || isAuthenticated)
        {
            try
            {
                await _antiforgery.ValidateRequestAsync(httpContext);
            }
            catch (AntiforgeryValidationException ex)
            {
                _logger.LogWarning(ex, "CSRF validation failed on {Method} {Path}",
                    httpContext.Request.Method, httpContext.Request.Path);

                context.Result = new ObjectResult(new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "CSRF Validation Failed",
                    Detail = "Invalid or missing anti-forgery CSRF token.",
                    Instance = $"{httpContext.Request.Method} {httpContext.Request.Path}"
                })
                {
                    StatusCode = StatusCodes.Status403Forbidden
                };
                return;
            }
        }

        await next();
    }
}

public sealed class EnforceJsonContentTypeFilter : IAsyncActionFilter
{
    private static readonly HashSet<string> BodyMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        HttpMethods.Post, HttpMethods.Put, HttpMethods.Patch
    };

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var request = context.HttpContext.Request;

        if (BodyMethods.Contains(request.Method) &&
            (request.ContentLength ?? 0) > 0 &&
            !request.Path.StartsWithSegments("/api/v1/webhooks"))
        {
            var contentType = request.ContentType;
            var isJson = !string.IsNullOrWhiteSpace(contentType) &&
                         (contentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) ||
                          contentType.StartsWith("application/problem+json", StringComparison.OrdinalIgnoreCase));

            if (!isJson)
            {
                context.Result = new ObjectResult(new ProblemDetails
                {
                    Status = StatusCodes.Status415UnsupportedMediaType,
                    Title = "Unsupported Media Type",
                    Detail = "Content-Type must be application/json.",
                    Instance = $"{request.Method} {request.Path}"
                })
                {
                    StatusCode = StatusCodes.Status415UnsupportedMediaType
                };
                return;
            }
        }

        await next();
    }
}

public sealed class HangfireAdminAuthorizationFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var httpContext = context.GetHttpContext();
        return httpContext.User.Identity?.IsAuthenticated == true &&
               (httpContext.User.IsInRole("Admin") || httpContext.User.IsInRole("SuperAdmin"));
    }
}
