using Giretra.Web.Models.Responses;

namespace Giretra.Web.Services;

public interface ILeaderboardService
{
    /// <param name="includePlayerCount">
    /// When true, the response carries the total number of ranked players (moderator-only data).
    /// </param>
    Task<LeaderboardResponse> GetLeaderboardAsync(bool includePlayerCount = false);
    Task<PlayerProfileResponse?> GetPlayerProfileAsync(Guid playerId);
}
