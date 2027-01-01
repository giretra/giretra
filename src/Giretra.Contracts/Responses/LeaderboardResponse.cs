namespace Giretra.Web.Models.Responses;

public sealed class LeaderboardResponse
{
    /// <summary>First page of the ranking. Further pages come from the players endpoint.</summary>
    public required IReadOnlyList<LeaderboardPlayerEntry> Players { get; init; }
    public required IReadOnlyList<LeaderboardAchieverEntry> TopAchievers { get; init; }
    public required IReadOnlyList<LeaderboardBotEntry> Bots { get; init; }
    /// <summary>Total number of ranked human players, not limited by the page size.</summary>
    public required int PlayerCount { get; init; }
    public required int BotCount { get; init; }
    /// <summary>The caller's own standing; null for anonymous callers.</summary>
    public LeaderboardViewerEntry? Me { get; init; }
    /// <summary>The ranked rows just above and below the caller, caller included. Empty when the caller is not ranked.</summary>
    public IReadOnlyList<LeaderboardPlayerEntry> Around { get; init; } = [];
}
