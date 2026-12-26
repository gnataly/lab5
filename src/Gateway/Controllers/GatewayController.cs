using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Gateway.Contracts;
using Gateway.Services;

namespace Gateway.Controllers;

[ApiController]
[Route("api/v1")]
public class GatewayController : ControllerBase
{
    private readonly GatewayOrchestrator _orchestrator;

    public GatewayController(GatewayOrchestrator orchestrator)
    {
        _orchestrator = orchestrator;
    }

    private string GetSubject()
    {
        return User.FindFirst("sub")?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? throw new UnauthorizedAccessException("JWT subject is missing");
    }

    [HttpGet("cars")]
    public async Task<ActionResult<PaginationResponse>> GetCars(
        [FromQuery] int page = 0,
        [FromQuery] int size = 10,
        [FromQuery] bool showAll = false)
    {
        return Ok(await _orchestrator.GetCarsAsync(page, size, showAll));
    }

    [HttpGet("rental")]
    public async Task<ActionResult<IReadOnlyList<RentalResponse>>> GetRentals()
    {
        return Ok(await _orchestrator.GetRentalsAsync(GetSubject()));
    }

    [HttpGet("rental/{rentalUid}")]
    public async Task<ActionResult<RentalResponse>> GetRental(Guid rentalUid)
    {
        try
        {
            return Ok(await _orchestrator.GetRentalAsync(GetSubject(), rentalUid));
        }
        catch (RentalNotFoundException)
        {
            return NotFound(new { message = "Rental not found" });
        }
    }

    [HttpPost("rental")]
    public async Task<ActionResult<CreateRentalResponse>> CreateRental(
        CreateRentalRequest request)
    {
        return Ok(await _orchestrator.CreateRentalAsync(GetSubject(), request));
    }

    [HttpPost("rental/{rentalUid}/finish")]
    public async Task<IActionResult> FinishRental(Guid rentalUid)
    {
        try
        {
            await _orchestrator.FinishRentalAsync(GetSubject(), rentalUid);
            return NoContent();
        }
        catch (RentalNotFoundException)
        {
            return NotFound(new { message = "Rental not found" });
        }
    }

    [HttpDelete("rental/{rentalUid}")]
    public async Task<IActionResult> CancelRental(Guid rentalUid)
    {
        try
        {
            await _orchestrator.CancelRentalAsync(GetSubject(), rentalUid);
            return NoContent();
        }
        catch (RentalNotFoundException)
        {
            return NotFound(new { message = "Rental not found" });
        }
    }
}
