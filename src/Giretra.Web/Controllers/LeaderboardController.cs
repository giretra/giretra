using Giretra.Web.Models.Responses;
using Giretra.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Giretra.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
public class LeaderboardController : ControllerBase
{
    private readonly ILeaderboardService _leaderboardService;

    public LeaderboardController(ILeaderboardService leaderboardService)
    {
        _leaderboardService = leaderboardService;
    }

    [HttpGet]
    public async Task<ActionResult<LeaderboardResponse>> GetLeaderboard()
    {
        // Signed-in callers also get their own rank and neighbours
        var user = HttpContext.Items["GiretraUser"] as Giretra.Model.Entities.User;
        var result = await _leaderboardService.GetLeaderboardAsync(user?.Id);
        return Ok(result);
    }

    [HttpGet("players")]
    public async Task<ActionResult<IReadOnlyList<LeaderboardPlayerEntry>>> GetPlayers(
        [FromQuery] int offset = 0,
        [FromQuery] int take = 20)
    {
        return Ok(await _leaderboardService.GetPlayersPageAsync(offset, take));
    }

    [HttpGet("players/{playerId:guid}")]
    public async Task<ActionResult<PlayerProfileResponse>> GetPlayerProfile(Guid playerId)
    {
        var profile = await _leaderboardService.GetPlayerProfileAsync(playerId);
        if (profile == null)
            return NotFound();
        return Ok(profile);
    }
}
