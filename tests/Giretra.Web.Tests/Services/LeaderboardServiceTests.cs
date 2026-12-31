using Giretra.Model;
using Giretra.Model.Entities;
using Giretra.Model.Enums;
using Giretra.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Giretra.Web.Tests.Services;

public sealed class LeaderboardServiceTests : IDisposable
{
    private readonly GiretraDbContext _db;
    private readonly LeaderboardService _service;

    public LeaderboardServiceTests()
    {
        var options = new DbContextOptionsBuilder<GiretraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _db = new GiretraDbContext(options);
        _service = new LeaderboardService(_db);
    }

    public void Dispose() => _db.Dispose();

    #region Empty state

    [Fact]
    public async Task GetLeaderboard_EmptyDatabase_ReturnsBothListsEmpty()
    {
        var result = await _service.GetLeaderboardAsync();

        Assert.Empty(result.Players);
        Assert.Empty(result.Bots);
        Assert.Equal(0, result.PlayerCount);
        Assert.Equal(0, result.BotCount);
    }

    #endregion

    #region Player ranking

    [Fact]
    public async Task GetLeaderboard_PlayersRankedByRatingDescending()
    {
        AddHuman("Alice", rating: 1800, gamesPlayed: 10, gamesWon: 7);
        AddHuman("Bob", rating: 1900, gamesPlayed: 10, gamesWon: 6);
        AddHuman("Carol", rating: 1700, gamesPlayed: 10, gamesWon: 8);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Equal(3, result.Players.Count);
        Assert.Equal("Bob", result.Players[0].DisplayName);
        Assert.Equal(1, result.Players[0].Rank);
        Assert.Equal("Alice", result.Players[1].DisplayName);
        Assert.Equal(2, result.Players[1].Rank);
        Assert.Equal("Carol", result.Players[2].DisplayName);
        Assert.Equal(3, result.Players[2].Rank);
    }

    [Fact]
    public async Task GetLeaderboard_PlayersTiedByRating_SortedByGamesWon()
    {
        AddHuman("Alice", rating: 1800, gamesPlayed: 10, gamesWon: 8);
        AddHuman("Bob", rating: 1800, gamesPlayed: 10, gamesWon: 6);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Equal("Alice", result.Players[0].DisplayName);
        Assert.Equal("Bob", result.Players[1].DisplayName);
    }

    [Fact]
    public async Task GetLeaderboard_PlayersWithFewerThan2Games_Excluded()
    {
        AddHuman("Eligible", rating: 1500, gamesPlayed: 2, gamesWon: 1);
        AddHuman("NotEnough", rating: 1600, gamesPlayed: 1, gamesWon: 1);
        AddHuman("Zero", rating: 1700, gamesPlayed: 0, gamesWon: 0);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Single(result.Players);
        Assert.Equal("Eligible", result.Players[0].DisplayName);
        Assert.Equal(1, result.PlayerCount);
    }

    [Fact]
    public async Task GetLeaderboard_ReturnsFirstPageAndRealTotal()
    {
        for (var i = 0; i < 110; i++)
            AddHuman($"Player{i}", rating: 1000 + i, gamesPlayed: 10, gamesWon: 5);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Equal(20, result.Players.Count);
        // The count is the real total, not limited by the page size
        Assert.Equal(110, result.PlayerCount);
        // Highest rated should be first
        Assert.Equal("Player109", result.Players[0].DisplayName);
    }

    [Fact]
    public async Task GetPlayersPage_ContinuesRanksPastTheFirstPage()
    {
        for (var i = 0; i < 45; i++)
            AddHuman($"Player{i}", rating: 1000 + i, gamesPlayed: 10, gamesWon: 5);
        await _db.SaveChangesAsync();

        var second = await _service.GetPlayersPageAsync(offset: 20, take: 20);
        var last = await _service.GetPlayersPageAsync(offset: 40, take: 20);

        Assert.Equal(20, second.Count);
        Assert.Equal(21, second[0].Rank);
        Assert.Equal("Player24", second[0].DisplayName);
        Assert.Equal(5, last.Count);
        Assert.Equal(45, last[^1].Rank);
        Assert.Equal("Player0", last[^1].DisplayName);
    }

    [Fact]
    public async Task GetPlayersPage_ClampsOutOfRangeArguments()
    {
        for (var i = 0; i < 60; i++)
            AddHuman($"Player{i}", rating: 1000 + i, gamesPlayed: 10, gamesWon: 5);
        await _db.SaveChangesAsync();

        var page = await _service.GetPlayersPageAsync(offset: -5, take: 500);

        Assert.Equal(50, page.Count);
        Assert.Equal(1, page[0].Rank);
    }

    #endregion

    #region Viewer standing

    [Fact]
    public async Task GetLeaderboard_NoUser_HasNoViewerStanding()
    {
        AddHuman("Alice", rating: 1800, gamesPlayed: 10, gamesWon: 7);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Null(result.Me);
        Assert.Empty(result.Around);
    }

    [Fact]
    public async Task GetLeaderboard_ViewerBeyondFirstPage_GetsRealRankAndNeighbours()
    {
        Player? viewer = null;
        for (var i = 0; i < 110; i++)
        {
            var p = AddHuman($"Player{i}", rating: 1000 + i, gamesPlayed: 10, gamesWon: 5);
            if (i == 9) viewer = p;
        }
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync(viewer!.UserId);

        // Player109 is rank 1, so Player9 is rank 101
        Assert.NotNull(result.Me);
        Assert.Equal(101, result.Me.Rank);
        Assert.Equal(viewer.Id, result.Me.PlayerId);
        Assert.Equal(1009, result.Me.Rating);
        Assert.Equal([99, 100, 101, 102, 103], result.Around.Select(e => e.Rank));
        Assert.Equal(viewer.Id, result.Around[2].PlayerId);
        Assert.Equal("Player11", result.Around[0].DisplayName);
    }

    [Fact]
    public async Task GetLeaderboard_ViewerAtTheTop_NeighboursStartAtRankOne()
    {
        AddHuman("Carol", rating: 1700, gamesPlayed: 10, gamesWon: 8);
        var alice = AddHuman("Alice", rating: 1900, gamesPlayed: 10, gamesWon: 7);
        AddHuman("Bob", rating: 1800, gamesPlayed: 10, gamesWon: 6);
        AddHuman("Dan", rating: 1600, gamesPlayed: 10, gamesWon: 6);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync(alice.UserId);

        Assert.Equal(1, result.Me!.Rank);
        Assert.Equal(["Alice", "Bob", "Carol"], result.Around.Select(e => e.DisplayName));
    }

    [Fact]
    public async Task GetLeaderboard_ViewerTiedOnRating_RankedByGamesWon()
    {
        AddHuman("Alice", rating: 1800, gamesPlayed: 10, gamesWon: 8);
        var bob = AddHuman("Bob", rating: 1800, gamesPlayed: 10, gamesWon: 6);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync(bob.UserId);

        Assert.Equal(2, result.Me!.Rank);
    }

    [Fact]
    public async Task GetLeaderboard_ViewerWithTooFewGames_IsUnrankedWithProgress()
    {
        AddHuman("Alice", rating: 1800, gamesPlayed: 10, gamesWon: 7);
        var rookie = AddHuman("Rookie", rating: 1010, gamesPlayed: 1, gamesWon: 1);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync(rookie.UserId);

        Assert.NotNull(result.Me);
        Assert.Null(result.Me.Rank);
        Assert.Equal(1, result.Me.GamesPlayed);
        Assert.Equal(2, result.Me.GamesRequired);
        Assert.Empty(result.Around);
    }

    [Fact]
    public async Task GetLeaderboard_UserWithoutPlayer_IsUnranked()
    {
        AddHuman("Alice", rating: 1800, gamesPlayed: 10, gamesWon: 7);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync(Guid.NewGuid());

        Assert.NotNull(result.Me);
        Assert.Null(result.Me.PlayerId);
        Assert.Null(result.Me.Rank);
        Assert.Equal(0, result.Me.GamesPlayed);
    }

    [Fact]
    public async Task GetLeaderboard_PrivateViewer_StillGetsOwnRank()
    {
        AddHuman("Alice", rating: 1800, gamesPlayed: 10, gamesWon: 7);
        var hidden = AddHuman("Hidden", rating: 1700, gamesPlayed: 10, gamesWon: 5, eloIsPublic: false);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync(hidden.UserId);

        Assert.Equal(2, result.Me!.Rank);
        // The row itself stays anonymous; the client recognises it by player id
        Assert.Equal("Anonymous Player", result.Around[1].DisplayName);
        Assert.Equal(hidden.Id, result.Around[1].PlayerId);
    }

    #endregion

    #region Player entries

    [Fact]
    public async Task GetLeaderboard_PlayerWinRateCalculation()
    {
        AddHuman("Player", rating: 1500, gamesPlayed: 20, gamesWon: 15);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Equal(75.0, result.Players[0].WinRate);
    }

    [Fact]
    public async Task GetLeaderboard_PlayerWithZeroGames_WinRateIsZero()
    {
        // Edge case: shouldn't appear (< 5 games), but verify the math
        AddHuman("Player", rating: 1500, gamesPlayed: 5, gamesWon: 0);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Equal(0.0, result.Players[0].WinRate);
    }

    #endregion

    #region Player privacy

    [Fact]
    public async Task GetLeaderboard_PrivatePlayer_ShowsAnonymous()
    {
        AddHuman("RealName", rating: 1500, gamesPlayed: 10, gamesWon: 5, eloIsPublic: false);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Single(result.Players);
        Assert.Equal("Anonymous Player", result.Players[0].DisplayName);
        Assert.Null(result.Players[0].AvatarUrl);
    }

    [Fact]
    public async Task GetLeaderboard_PublicPlayer_ShowsRealNameAndAvatar()
    {
        AddHuman("Alice", rating: 1500, gamesPlayed: 10, gamesWon: 5, avatarUrl: "https://example.com/alice.png");
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Equal("Alice", result.Players[0].DisplayName);
        Assert.Equal("https://example.com/alice.png", result.Players[0].AvatarUrl);
    }

    #endregion

    #region Top achievers

    [Fact]
    public async Task GetLeaderboard_NoAchievements_TopAchieversEmpty()
    {
        AddHuman("Alice", rating: 1800, gamesPlayed: 10, gamesWon: 7);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Empty(result.TopAchievers);
    }

    [Fact]
    public async Task GetLeaderboard_TopAchieversRankedByPointsDescending()
    {
        AddHuman("Alice", rating: 1800, gamesPlayed: 10, gamesWon: 7);
        AddHuman("Bob", rating: 1900, gamesPlayed: 10, gamesWon: 6);
        AddAchievements("Alice", tiers: [5, 4]);   // 9 points
        AddAchievements("Bob", tiers: [1, 2, 3]);  // 6 points
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Equal(2, result.TopAchievers.Count);
        Assert.Equal("Alice", result.TopAchievers[0].DisplayName);
        Assert.Equal(1, result.TopAchievers[0].Rank);
        Assert.Equal(9, result.TopAchievers[0].AchievementPoints);
        Assert.Equal(2, result.TopAchievers[0].AchievementCount);
        Assert.Equal("Bob", result.TopAchievers[1].DisplayName);
        Assert.Equal(2, result.TopAchievers[1].Rank);
        Assert.Equal(6, result.TopAchievers[1].AchievementPoints);
    }

    [Fact]
    public async Task GetLeaderboard_TopAchieversTiedOnPoints_SortedByCount()
    {
        AddHuman("Alice", rating: 1800, gamesPlayed: 10, gamesWon: 7);
        AddHuman("Bob", rating: 1900, gamesPlayed: 10, gamesWon: 6);
        AddAchievements("Alice", tiers: [4]);      // 4 points, 1 achievement
        AddAchievements("Bob", tiers: [1, 3]);     // 4 points, 2 achievements
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Equal("Bob", result.TopAchievers[0].DisplayName);
        Assert.Equal("Alice", result.TopAchievers[1].DisplayName);
    }

    [Fact]
    public async Task GetLeaderboard_TopAchieversTiedOnPointsAndCount_SortedByRating()
    {
        AddHuman("Alice", rating: 1600, gamesPlayed: 10, gamesWon: 7);
        AddHuman("Bob", rating: 1900, gamesPlayed: 10, gamesWon: 6);
        AddAchievements("Alice", tiers: [2, 2]); // 4 points, 2 achievements
        AddAchievements("Bob", tiers: [1, 3]);   // 4 points, 2 achievements
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Equal("Bob", result.TopAchievers[0].DisplayName);
        Assert.Equal("Alice", result.TopAchievers[1].DisplayName);
    }

    [Fact]
    public async Task GetLeaderboard_TopAchievers_ExcludesBots()
    {
        AddHuman("Alice", rating: 1800, gamesPlayed: 10, gamesWon: 7);
        AddBot("Bot1", rating: 1500, gamesPlayed: 10, gamesWon: 5);
        AddAchievements("Alice", tiers: [1]);
        AddBotAchievements("Bot1", tiers: [5, 5]);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Single(result.TopAchievers);
        Assert.Equal("Alice", result.TopAchievers[0].DisplayName);
    }

    [Fact]
    public async Task GetLeaderboard_TopAchievers_PrivatePlayerShowsAnonymous()
    {
        AddHuman("Secret", rating: 1800, gamesPlayed: 10, gamesWon: 7,
            eloIsPublic: false, avatarUrl: "https://example.com/s.png");
        AddAchievements("Secret", tiers: [3]);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Single(result.TopAchievers);
        Assert.Equal("Anonymous Player", result.TopAchievers[0].DisplayName);
        Assert.Null(result.TopAchievers[0].AvatarUrl);
    }

    [Fact]
    public async Task GetLeaderboard_TopAchievers_LimitedTo15()
    {
        for (var i = 0; i < 20; i++)
        {
            AddHuman($"Player{i}", rating: 1500, gamesPlayed: 10, gamesWon: 5);
            AddAchievements($"Player{i}", tiers: [i % 5 + 1]);
        }
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Equal(15, result.TopAchievers.Count);
        Assert.Equal(5, result.TopAchievers[0].AchievementPoints);
    }

    #endregion

    #region Bot ranking

    [Fact]
    public async Task GetLeaderboard_BotsRankedIndependently()
    {
        AddHuman("Alice", rating: 1800, gamesPlayed: 10, gamesWon: 7);
        AddBot("StrongBot", rating: 1900, gamesPlayed: 50, gamesWon: 30);
        AddBot("WeakBot", rating: 1400, gamesPlayed: 50, gamesWon: 20);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        // Player list has only Alice
        Assert.Single(result.Players);
        Assert.Equal(1, result.Players[0].Rank);

        // Bot list is independent
        Assert.Equal(2, result.Bots.Count);
        Assert.Equal("StrongBot", result.Bots[0].DisplayName);
        Assert.Equal(1, result.Bots[0].Rank);
        Assert.Equal("WeakBot", result.Bots[1].DisplayName);
        Assert.Equal(2, result.Bots[1].Rank);
    }

    [Fact]
    public async Task GetLeaderboard_BotsNoMinimumGamesRequired()
    {
        AddBot("NewBot", rating: 1500, gamesPlayed: 0, gamesWon: 0);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Single(result.Bots);
        Assert.Equal("NewBot", result.Bots[0].DisplayName);
    }

    [Fact]
    public async Task GetLeaderboard_InactiveBots_Excluded()
    {
        AddBot("ActiveBot", rating: 1500, gamesPlayed: 10, gamesWon: 5, isActive: true);
        AddBot("InactiveBot", rating: 1800, gamesPlayed: 10, gamesWon: 8, isActive: false);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Single(result.Bots);
        Assert.Equal("ActiveBot", result.Bots[0].DisplayName);
        Assert.Equal(1, result.BotCount);
    }

    [Fact]
    public async Task GetLeaderboard_BotUsesOwnRating_NotPlayerElo()
    {
        var bot = new Bot
        {
            Id = Guid.NewGuid(),
            AgentType = "TestAgent",
            AgentTypeFactory = "TestFactory",
            DisplayName = "TestBot",
            Rating = 1700,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _db.Bots.Add(bot);

        var player = new Player
        {
            Id = Guid.NewGuid(),
            PlayerType = PlayerType.Bot,
            BotId = bot.Id,
            Bot = bot,
            EloRating = 1200, // Different from Bot.Rating
            GamesPlayed = 10,
            GamesWon = 5,
        };
        _db.Players.Add(player);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Equal(1700, result.Bots[0].Rating);
    }

    [Fact]
    public async Task GetLeaderboard_BotMetadata_AuthorAndDifficulty()
    {
        AddBot("CleverBot", rating: 1600, gamesPlayed: 20, gamesWon: 12,
            author: "John", difficulty: 3);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Equal("John", result.Bots[0].Author);
        Assert.Equal(3, result.Bots[0].Difficulty);
    }

    [Fact]
    public async Task GetLeaderboard_BotWithNoAuthor_AuthorIsNull()
    {
        AddBot("SimpleBot", rating: 1500, gamesPlayed: 10, gamesWon: 5, author: null);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Null(result.Bots[0].Author);
    }

    [Fact]
    public async Task GetLeaderboard_BotsSortedByRatingThenWinRate()
    {
        AddBot("BotA", rating: 1600, gamesPlayed: 20, gamesWon: 10); // 50% win
        AddBot("BotB", rating: 1600, gamesPlayed: 20, gamesWon: 14); // 70% win
        AddBot("BotC", rating: 1700, gamesPlayed: 20, gamesWon: 8);  // 40% win
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Equal("BotC", result.Bots[0].DisplayName); // Highest rating
        Assert.Equal("BotB", result.Bots[1].DisplayName); // Same rating as BotA, higher win rate
        Assert.Equal("BotA", result.Bots[2].DisplayName);
    }

    #endregion

    #region Counts

    [Fact]
    public async Task GetLeaderboard_CountsMatchListLengths()
    {
        AddHuman("Alice", rating: 1800, gamesPlayed: 10, gamesWon: 7);
        AddHuman("Bob", rating: 1700, gamesPlayed: 10, gamesWon: 5);
        AddBot("Bot1", rating: 1500, gamesPlayed: 10, gamesWon: 5);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Equal(result.Players.Count, result.PlayerCount);
        Assert.Equal(result.Bots.Count, result.BotCount);
    }

    #endregion

    #region Player profile

    [Fact]
    public async Task GetPlayerProfile_HumanPlayer_ReturnsProfile()
    {
        AddHuman("Alice", rating: 1800, gamesPlayed: 10, gamesWon: 7, avatarUrl: "https://example.com/a.png");
        await _db.SaveChangesAsync();

        var playerId = _db.Players.First(p => p.PlayerType == PlayerType.Human).Id;
        var profile = await _service.GetPlayerProfileAsync(playerId);

        Assert.NotNull(profile);
        Assert.False(profile.IsBot);
        Assert.Equal("Alice", profile.DisplayName);
        Assert.Equal(1800, profile.EloRating);
        Assert.Equal(10, profile.GamesPlayed);
        Assert.Equal(7, profile.GamesWon);
        Assert.Equal("https://example.com/a.png", profile.AvatarUrl);
    }

    [Fact]
    public async Task GetPlayerProfile_PrivateHuman_HidesEloAndAvatar()
    {
        AddHuman("Private", rating: 1800, gamesPlayed: 10, gamesWon: 7,
            eloIsPublic: false, avatarUrl: "https://example.com/p.png");
        await _db.SaveChangesAsync();

        var playerId = _db.Players.First().Id;
        var profile = await _service.GetPlayerProfileAsync(playerId);

        Assert.NotNull(profile);
        Assert.Null(profile.EloRating);
        Assert.Null(profile.AvatarUrl);
    }

    [Fact]
    public async Task GetPlayerProfile_Bot_ReturnsBotProfile()
    {
        AddBot("CleverBot", rating: 1700, gamesPlayed: 50, gamesWon: 30,
            author: "John", difficulty: 3);
        await _db.SaveChangesAsync();

        var playerId = _db.Players.First(p => p.PlayerType == PlayerType.Bot).Id;
        var profile = await _service.GetPlayerProfileAsync(playerId);

        Assert.NotNull(profile);
        Assert.True(profile.IsBot);
        Assert.Equal("CleverBot", profile.DisplayName);
        Assert.Equal(1700, profile.BotRating);
        Assert.Equal("John", profile.Author);
        Assert.Equal((short)3, profile.Difficulty);
        Assert.Equal(50, profile.GamesPlayed);
        Assert.Equal(30, profile.GamesWon);
    }

    [Fact]
    public async Task GetPlayerProfile_NonExistentId_ReturnsNull()
    {
        var profile = await _service.GetPlayerProfileAsync(Guid.NewGuid());

        Assert.Null(profile);
    }

    [Fact]
    public async Task GetLeaderboard_EntriesContainPlayerIds()
    {
        AddHuman("Alice", rating: 1800, gamesPlayed: 10, gamesWon: 7);
        AddBot("Bot1", rating: 1500, gamesPlayed: 10, gamesWon: 5);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.NotEqual(Guid.Empty, result.Players[0].PlayerId);
        Assert.NotEqual(Guid.Empty, result.Bots[0].PlayerId);
    }

    #endregion

    #region Mixed scenarios

    [Fact]
    public async Task GetLeaderboard_OnlyBots_PlayerListEmpty()
    {
        AddBot("Bot1", rating: 1500, gamesPlayed: 10, gamesWon: 5);
        AddBot("Bot2", rating: 1600, gamesPlayed: 10, gamesWon: 6);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Empty(result.Players);
        Assert.Equal(0, result.PlayerCount);
        Assert.Equal(2, result.Bots.Count);
        Assert.Equal(2, result.BotCount);
    }

    [Fact]
    public async Task GetLeaderboard_OnlyPlayers_BotListEmpty()
    {
        AddHuman("Alice", rating: 1800, gamesPlayed: 10, gamesWon: 7);
        await _db.SaveChangesAsync();

        var result = await _service.GetLeaderboardAsync();

        Assert.Single(result.Players);
        Assert.Equal(1, result.PlayerCount);
        Assert.Empty(result.Bots);
        Assert.Equal(0, result.BotCount);
    }

    #endregion

    #region Helpers

    private Player AddHuman(
        string displayName,
        int rating,
        int gamesPlayed,
        int gamesWon,
        bool eloIsPublic = true,
        string? avatarUrl = null)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            KeycloakId = Guid.NewGuid(),
            Username = displayName.ToLowerInvariant(),
            DisplayName = displayName,
            AvatarUrl = avatarUrl,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        };
        _db.Users.Add(user);

        var player = new Player
        {
            Id = Guid.NewGuid(),
            PlayerType = PlayerType.Human,
            UserId = user.Id,
            User = user,
            EloRating = rating,
            EloIsPublic = eloIsPublic,
            GamesPlayed = gamesPlayed,
            GamesWon = gamesWon,
        };
        _db.Players.Add(player);
        return player;
    }

    private void AddAchievements(string displayName, int[] tiers)
    {
        var player = _db.Players.Local
            .First(p => p.User != null && p.User.DisplayName == displayName);
        AddAchievementsFor(player, tiers);
    }

    private void AddBotAchievements(string displayName, int[] tiers)
    {
        var player = _db.Players.Local
            .First(p => p.Bot != null && p.Bot.DisplayName == displayName);
        AddAchievementsFor(player, tiers);
    }

    private void AddAchievementsFor(Player player, int[] tiers)
    {
        foreach (var tier in tiers)
        {
            var achievement = new Achievement
            {
                Id = Guid.NewGuid(),
                Code = Guid.NewGuid().ToString(),
                Name = $"Achievement T{tier}",
                Category = "test",
                Tier = tier,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow,
            };
            _db.Achievements.Add(achievement);

            _db.PlayerAchievements.Add(new PlayerAchievement
            {
                Id = Guid.NewGuid(),
                PlayerId = player.Id,
                Player = player,
                AchievementId = achievement.Id,
                Achievement = achievement,
                MatchId = Guid.NewGuid(),
                EarnedAt = DateTimeOffset.UtcNow,
            });
        }
    }

    private void AddBot(
        string displayName,
        int rating,
        int gamesPlayed,
        int gamesWon,
        bool isActive = true,
        string? author = null,
        short difficulty = 1)
    {
        var bot = new Bot
        {
            Id = Guid.NewGuid(),
            AgentType = $"Agent_{displayName}",
            AgentTypeFactory = $"Factory_{displayName}",
            DisplayName = displayName,
            Rating = rating,
            IsActive = isActive,
            Author = author,
            Difficulty = difficulty,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _db.Bots.Add(bot);

        var player = new Player
        {
            Id = Guid.NewGuid(),
            PlayerType = PlayerType.Bot,
            BotId = bot.Id,
            Bot = bot,
            EloRating = rating,
            GamesPlayed = gamesPlayed,
            GamesWon = gamesWon,
        };
        _db.Players.Add(player);
    }

    #endregion
}
