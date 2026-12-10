using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Diagnostics;

[ApiController]
public sealed class TraceController(DiagnosticAccess access, TraceStore store) : ControllerBase
{
    [HttpGet("/api/_diagnostics/traces/{traceId}")]
    public IActionResult Get(string traceId)
    {
        Response.Headers.CacheControl = "no-store";
        if (access.Session(HttpContext) is not { } owner) return NotFound();
        if (traceId.Length != 32 || !traceId.All(char.IsAsciiHexDigit) || traceId.All(c => c == '0'))
            return BadRequest();
        var trace = store.Read(traceId.ToLowerInvariant(), owner);
        if (trace is null) return NotFound();
        return StatusCode(trace.Completed ? 200 : 202, trace);
    }
}
