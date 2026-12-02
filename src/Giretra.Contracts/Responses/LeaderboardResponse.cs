namespace Giretra.Web.Models.Responses;

public sealed class LeaderboardResponse
{
    public required IReadOnlyList<LeaderboardPlayerEntry> Players { get; init; }
    public required IReadOnlyList<LeaderboardAchieverEntry> TopAchievers { get; init; }
    public required IReadOnlyList<LeaderboardBotEntry> Bots { get; init; }
    /// <summary>
    /// Total number of ranked human players. Only populated for moderators; null for everyone else.
    /// </summary>
    public int? PlayerCount { get; init; }
    public required int BotCount { get; init; }
}
