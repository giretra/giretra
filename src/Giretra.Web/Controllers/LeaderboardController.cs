using Giretra.Web.Auth;
using Giretra.Web.Models.Responses;
using Giretra.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Giretra.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
public class LeaderboardController : ControllerBase
{
    private readonly ILeaderboardService _leaderboardService;
    private readonly IAuthorizationService _authorization;

    public LeaderboardController(ILeaderboardService leaderboardService, IAuthorizationService authorization)
    {
        _leaderboardService = leaderboardService;
        _authorization = authorization;
    }

    [HttpGet]
    public async Task<ActionResult<LeaderboardResponse>> GetLeaderboard()
    {
        // The total player count is moderator-only; everyone else gets null
        var isModerator = (await _authorization.AuthorizeAsync(User, AuthPolicies.Moderator)).Succeeded;
        var result = await _leaderboardService.GetLeaderboardAsync(includePlayerCount: isModerator);
        return Ok(result);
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
