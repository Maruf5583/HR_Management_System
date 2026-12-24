namespace Hrms.Web.Infrastructure;

public static class SecurityHeaders
{
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app, bool isDevelopment)
    {
        // Views still use inline scripts and handlers, so script-src needs 'unsafe-inline'.
        // The other directives still block foreign scripts, framing, plugins and form hijacking.
        var connect = isDevelopment ? "'self' ws: wss: http://localhost:*" : "'self'";
        var policy = string.Join("; ",
            "default-src 'self'",
            "script-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net",
            "style-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net https://fonts.googleapis.com",
            "font-src 'self' data: https://cdn.jsdelivr.net https://fonts.gstatic.com",
            "img-src 'self' data: blob:",
            $"connect-src {connect}",
            "object-src 'none'",
            "base-uri 'self'",
            "form-action 'self'",
            "frame-ancestors 'none'");

        return app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;
            headers.ContentSecurityPolicy = policy;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";

            // Signed-in pages hold personal data: keep them out of shared and back-button caches.
            context.Response.OnStarting(() =>
            {
                if (context.User.Identity?.IsAuthenticated == true && !headers.ContainsKey("Cache-Control"))
                {
                    headers.CacheControl = "no-store";
                }
                return Task.CompletedTask;
            });

            await next();
        });
    }

    /// <summary>Uploaded files are data: they may be shown, never run.</summary>
    public static void HardenUpload(Microsoft.AspNetCore.StaticFiles.StaticFileResponseContext context)
    {
        if (context.Context.Request.Path.StartsWithSegments("/uploads"))
        {
            context.Context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        }
    }
}
