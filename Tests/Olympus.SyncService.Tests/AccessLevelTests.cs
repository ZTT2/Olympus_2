using System.Text.Json.Nodes;
using Olympus.SyncService.Accounts;

namespace Olympus.SyncService.Tests;

/// <summary>A pushed <c>Users</c> row carries the app's level number (D164); every level the app has must read back.</summary>
public sealed class AccessLevelTests
{
    [Theory]
    [InlineData(0, AccessLevel.Administrator)]
    [InlineData(1, AccessLevel.Physicist)]
    [InlineData(2, AccessLevel.Client)]
    [InlineData(3, AccessLevel.Trainee)]
    public void FromPayload_ReadsEveryAppLevelNumber(int number, string expected) =>
        Assert.Equal(expected, AccessLevel.FromPayload(JsonNode.Parse(number.ToString())));  // parsed, as a pushed payload is

    [Theory]
    [InlineData("Trainee", "Trainee")]
    [InlineData("Client", "Client")]
    [InlineData("Root", null)]
    public void FromPayload_ReadsNames(string name, string? expected) =>
        Assert.Equal(expected, AccessLevel.FromPayload(JsonNode.Parse($"\"{name}\"")));

    [Fact]
    public void FromPayload_RefusesAnUnknownNumber() => Assert.Null(AccessLevel.FromPayload(JsonNode.Parse("4")));
}
