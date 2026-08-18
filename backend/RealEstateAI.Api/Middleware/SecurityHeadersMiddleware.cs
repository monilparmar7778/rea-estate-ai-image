namespace RealEstateAI.Api.Middleware;

/// <summary>
/// Phase 26 ("Application Security Hardening"). This API serves only JSON
/// and, when Storage:Provider=Local, static image files under /uploads -
/// never HTML it generated itself - so a strict, unconditional header set
/// is safe: there's no legitimate reason a browser should execute a
/// script, load a frame, or send a Referer header cross-origin from a
/// response this API produced. Headers are added unconditionally (not
/// content-type-gated) since the values are safe no-ops for a JSON/image
/// response and there's no scenario here where a looser policy is needed.
/// </summary>
public class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;

    public SecurityHeadersMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;

        // Stops a browser from MIME-sniffing a response into executing it
        // as something other than its declared Content-Type.
        headers["X-Content-Type-Options"] = "nosniff";

        // This API is never meant to be framed by any page - blocks
        // clickjacking-style embedding outright.
        headers["X-Frame-Options"] = "DENY";

        // Never leak the full referring URL (which could include a JWT in
        // a query string, a search term, etc.) to a cross-origin request;
        // same-origin requests still get the full path.
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";

        // This API never serves a page that should invoke any of these
        // browser features.
        headers["Permissions-Policy"] = "geolocation=(), camera=(), microphone=(), payment=()";

        // default-src 'none' is safe precisely because this API never
        // returns HTML/JS/CSS of its own - only JSON and static images.
        // frame-ancestors 'none' backs up X-Frame-Options for browsers
        // that only honor CSP.
        headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";

        return _next(context);
    }
}
