using Giretra.Web.Models.Responses;

namespace Giretra.Web.Services;

public interface ILeaderboardService
{
    /// <param name="userId">
    /// The signed-in user, if any. When given, the response carries that player's own rank and neighbours.
    /// </param>
    Task<LeaderboardResponse> GetLeaderboardAsync(Guid? userId = null);

    /// <summary>One page of the player ranking, in rank order.</summary>
    Task<IReadOnlyList<LeaderboardPlayerEntry>> GetPlayersPageAsync(int offset, int take);

    Task<PlayerProfileResponse?> GetPlayerProfileAsync(Guid playerId);
}
