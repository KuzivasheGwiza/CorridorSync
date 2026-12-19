using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using CorridorSync.Infrastructure;

namespace CorridorSync.Api.Controllers;

[ApiController]
[AllowAnonymous, IgnoreAntiforgeryToken]
[Route("api/v1/simulator/edi/{authority}")]
public sealed class SimulatedCustomsController : ControllerBase
{
    private static volatile bool _outage;
    [HttpPost]
    public IActionResult Submit(string authority, [FromHeader(Name = "X-Simulate-Outage")] bool outage = false)
    {
        if (Request.Headers["X-Simulator-Key"] != DependencyInjection.SimulatorKey) return Unauthorized();
        if (outage || _outage) return StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (!Guid.TryParse(Request.Headers["Idempotency-Key"], out var messageId)) return BadRequest();
        return Ok(new { Mrn = $"{authority}-{messageId:N}" });
    }
    [HttpPut("outage")]
    public IActionResult SetOutage([FromBody] OutageRequest request)
    {
        if (Request.Headers["X-Simulator-Key"] != DependencyInjection.SimulatorKey) return Unauthorized();
        _outage = request.Enabled;
        return NoContent();
    }
    public sealed record OutageRequest(bool Enabled);
}
