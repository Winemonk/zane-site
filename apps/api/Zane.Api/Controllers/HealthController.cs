using Microsoft.AspNetCore.Mvc;

namespace Zane.Api.Controllers;

[ApiController]
[Route("api/health")]
public sealed class HealthController : ControllerBase
{
    [HttpGet]
    public ActionResult<HealthResponse> Get()
    {
        return Ok(new HealthResponse("healthy"));
    }
}

public sealed record HealthResponse(string Status);
