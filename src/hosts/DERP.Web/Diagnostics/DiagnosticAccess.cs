using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace DERP.Web.Diagnostics;

/// <summary>Trusted-local developer session, not ERP authentication or an audit identity.</summary>
public sealed class DiagnosticAccess(IHostEnvironment environment, IOptions<DiagnosticOptions> options,
    IDataProtectionProvider protection, TimeProvider clock)
{
    public const string CookieName = ".Derp.Diagnostics";
    private readonly IDataProtector protector = protection.CreateProtector("DERP.LocalDiagnostics.Session.v1");

    public bool Allowed(HttpContext context)
    {
        var request = context.Request;
        if (!environment.IsDevelopment() || !options.Value.Enabled
            || request.Host.Host.Trim('[', ']') is not ("localhost" or "127.0.0.1" or "::1")
            || context.Connection.RemoteIpAddress is not { } peer || !IPAddress.IsLoopback(peer)) return false;
        // Forwarded headers do not grant access. Bind to this direct request's actual origin.
        if (request.Headers.TryGetValue("Origin", out var origin)
            && (origin.Count != 1 || !Uri.TryCreate(origin[0], UriKind.Absolute, out var uri)
                || uri.GetLeftPart(UriPartial.Authority) != request.Scheme + "://" + request.Host.Value)) return false;
        if (request.Headers.TryGetValue("Sec-Fetch-Site", out var site)
            && (site.Count != 1 || site[0] is not ("same-origin" or "none"))) return false;
        return true;
    }

    public string? Session(HttpContext context, bool create = false)
    {
        if (!Allowed(context)) return null;
        var owner = Read(context.Request.Cookies[CookieName]);
        if (owner is not null || !create) return owner;
        owner = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var expires = clock.GetUtcNow().AddMinutes(5);
        var token = protector.Protect(owner + ":" + expires.UtcTicks.ToString(CultureInfo.InvariantCulture));
        context.Response.Cookies.Append(CookieName, token, new CookieOptions
        {
            HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = context.Request.IsHttps,
            Path = "/", Expires = expires, MaxAge = TimeSpan.FromMinutes(5), IsEssential = true
        });
        return owner;
    }

    private string? Read(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 2048) return null;
        try
        {
            var parts = protector.Unprotect(token).Split(':');
            if (parts.Length == 2 && parts[0].Length == 64 && parts[0].All(char.IsAsciiHexDigit)
                && long.TryParse(parts[1], CultureInfo.InvariantCulture, out var expires)
                && expires > clock.GetUtcNow().UtcTicks) return parts[0];
        }
        catch (CryptographicException) { }
        return null;
    }
}

public sealed record DiagnosticCapture(string TraceId);
