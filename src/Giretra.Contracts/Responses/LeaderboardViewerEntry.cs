namespace Giretra.Web.Models.Responses;

/// <summary>
/// Where the signed-in player stands on the player leaderboard.
/// </summary>
public sealed class LeaderboardViewerEntry
{
    /// <summary>Null when the user has not played yet.</summary>
    public Guid? PlayerId { get; init; }
    /// <summary>Position among all ranked players; null until enough rated games are played.</summary>
    public int? Rank { get; init; }
    public required int Rating { get; init; }
    public required int GamesPlayed { get; init; }
    public required double WinRate { get; init; }
    /// <summary>Number of games needed to appear on the leaderboard.</summary>
    public required int GamesRequired { get; init; }
}
