using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TimeClock.Api.Tests.Api;

/// <summary>
/// Test-only endpoints, added to the app as an application part only when a test asks for
/// them. <see cref="Unmarked"/> has no authorization attributes at all: it stands for "a new
/// endpoint someone forgot to protect".
/// </summary>
[ApiController]
[Route("test-probe")]
public sealed class ProbeController : ControllerBase
{
    [HttpGet("unmarked")]
    public IActionResult Unmarked() => Ok(new { reached = true });

    [AllowAnonymous]
    [HttpGet("throw")]
    public IActionResult Throw() => throw new InvalidOperationException("Secret internal detail from the probe.");
}
