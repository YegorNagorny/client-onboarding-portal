namespace Backend.Infrastructure;

/// <summary>
/// Adds a small set of security headers to every response. These headers are
/// inexpensive defence-in-depth defaults; a real CSP for the SPA itself is set
/// by whichever component serves the Frontend's static files (Vite in dev, the
/// reverse proxy / static hosting in production).
/// </summary>
public static class SecurityHeadersMiddleware
{
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app)
    {
        return app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;

            // Block content type sniffing.
            headers["X-Content-Type-Options"] = "nosniff";

            // Disallow framing entirely; the portal does not embed itself anywhere.
            headers["X-Frame-Options"] = "DENY";

            // Send the origin (no path) when navigating cross-origin; full URL same-origin.
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";

            // Lock down powerful browser APIs we never use.
            headers["Permissions-Policy"] = "geolocation=(), microphone=(), camera=(), payment=()";

            // Cross-origin isolation defaults appropriate for a backend API.
            headers["X-Permitted-Cross-Domain-Policies"] = "none";

            await next();
        });
    }
}
