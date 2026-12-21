using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PtcgpTracker.Api.Tests.Infrastructure;

namespace PtcgpTracker.Api.Tests.Endpoints;

[Collection(ApiTestCollection.Name)]
public class CollectionEndpointsTests(PostgresApiFixture fixture)
{
    [Fact]
    public async Task Get_Unauthenticated_ReturnsUnauthorized()
    {
        var client = fixture.Factory.CreateClient();

        var response = await client.GetAsync("/api/collection");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Get_InitiallyEmpty_ForNewUser()
    {
        var client = await fixture.Factory.CreateAuthenticatedClientAsync();

        var entries = await client.GetFromJsonAsync<JsonElement>("/api/collection");

        Assert.Equal(0, entries.GetArrayLength());
    }

    [Fact]
    public async Task Put_UnknownCardId_ReturnsBadRequest()
    {
        var client = await fixture.Factory.CreateAuthenticatedClientAsync();

        var response = await client.PutAsJsonAsync("/api/collection/not-a-real-card", new { ownedCount = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Put_ValidCardId_UpsertsAndIsReflectedInGet()
    {
        var client = await fixture.Factory.CreateAuthenticatedClientAsync();

        var put = await client.PutAsJsonAsync("/api/collection/a1-001", new { ownedCount = 3 });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var entries = await client.GetFromJsonAsync<List<JsonElement>>("/api/collection");
        var entry = Assert.Single(entries!);
        Assert.Equal("a1-001", entry.GetProperty("cardId").GetString());
        Assert.Equal(3, entry.GetProperty("ownedCount").GetInt32());
    }

    [Fact]
    public async Task Put_OwnedCountZero_DeletesTheEntry()
    {
        var client = await fixture.Factory.CreateAuthenticatedClientAsync();
        await client.PutAsJsonAsync("/api/collection/a1-001", new { ownedCount = 2 });

        var put = await client.PutAsJsonAsync("/api/collection/a1-001", new { ownedCount = 0 });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var entries = await client.GetFromJsonAsync<List<JsonElement>>("/api/collection");
        Assert.Empty(entries!);
    }

    [Fact]
    public async Task Summary_GroupsOwnedCardsBySetCode()
    {
        var client = await fixture.Factory.CreateAuthenticatedClientAsync();
        await client.PutAsJsonAsync("/api/collection/a1-001", new { ownedCount = 2 });
        await client.PutAsJsonAsync("/api/collection/a1-002", new { ownedCount = 1 });
        await client.PutAsJsonAsync("/api/collection/a2-001", new { ownedCount = 5 });

        var summary = await client.GetFromJsonAsync<List<JsonElement>>("/api/collection/summary") ?? [];

        var a1 = summary.Single(s => s.GetProperty("setCode").GetString() == "a1");
        Assert.Equal(2, a1.GetProperty("ownedUniqueCards").GetInt32());
        Assert.Equal(3, a1.GetProperty("ownedCopiesTotal").GetInt32());

        var a2 = summary.Single(s => s.GetProperty("setCode").GetString() == "a2");
        Assert.Equal(1, a2.GetProperty("ownedUniqueCards").GetInt32());
        Assert.Equal(5, a2.GetProperty("ownedCopiesTotal").GetInt32());
    }

    [Fact]
    public async Task Delete_RemovesTheEntry()
    {
        var client = await fixture.Factory.CreateAuthenticatedClientAsync();
        await client.PutAsJsonAsync("/api/collection/a1-001", new { ownedCount = 1 });

        var delete = await client.DeleteAsync("/api/collection/a1-001");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        var entries = await client.GetFromJsonAsync<List<JsonElement>>("/api/collection");
        Assert.Empty(entries!);
    }

    [Fact]
    public async Task Put_LinkedCardId_AppliesOwnershipToEveryReprint_ButNotTheUnrelatedReverseFoil()
    {
        using var factory = LinkedCardsTestFactory.Create(fixture);
        var client = await factory.CreateAuthenticatedClientAsync();

        // a4b-001 is clicked, but it's the same real-world card as a1-001.
        var put = await client.PutAsJsonAsync("/api/collection/a4b-001", new { ownedCount = 4 });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var putEntries = await put.Content.ReadFromJsonAsync<List<JsonElement>>() ?? [];
        var putIds = putEntries.Select(e => e.GetProperty("cardId").GetString()!).ToHashSet();
        Assert.Equal(new HashSet<string> { "a1-001", "a4b-001" }, putIds);
        Assert.All(putEntries, e => Assert.Equal(4, e.GetProperty("ownedCount").GetInt32()));

        var entries = await client.GetFromJsonAsync<List<JsonElement>>("/api/collection") ?? [];
        var entriesById = entries.ToDictionary(e => e.GetProperty("cardId").GetString()!);
        Assert.Equal(4, entriesById["a1-001"].GetProperty("ownedCount").GetInt32());
        Assert.Equal(4, entriesById["a4b-001"].GetProperty("ownedCount").GetInt32());
        // a4b-002 is the pack's own reverse-foil pull — a different print, not owned by this.
        Assert.DoesNotContain("a4b-002", entriesById.Keys);
    }

    [Fact]
    public async Task Put_EitherIdInAGroup_UpdatesTheSameUnderlyingRow()
    {
        using var factory = LinkedCardsTestFactory.Create(fixture);
        var client = await factory.CreateAuthenticatedClientAsync();

        await client.PutAsJsonAsync("/api/collection/a1-001", new { ownedCount = 2 });
        // a4b-001 released later than a1-001, so a1-001 is the group's canonical id — this must
        // update that same row, not add a second one.
        await client.PutAsJsonAsync("/api/collection/a4b-001", new { ownedCount = 7 });

        var entries = await client.GetFromJsonAsync<List<JsonElement>>("/api/collection") ?? [];
        Assert.Equal(2, entries.Count);
        Assert.All(entries, e => Assert.Equal(7, e.GetProperty("ownedCount").GetInt32()));
    }

    [Fact]
    public async Task Summary_AttributesALinkedCardToEverySetInItsGroup()
    {
        using var factory = LinkedCardsTestFactory.Create(fixture);
        var client = await factory.CreateAuthenticatedClientAsync();

        await client.PutAsJsonAsync("/api/collection/a4b-001", new { ownedCount = 1 });

        var summary = await client.GetFromJsonAsync<List<JsonElement>>("/api/collection/summary") ?? [];

        var a1 = summary.Single(s => s.GetProperty("setCode").GetString() == "a1");
        Assert.Equal(1, a1.GetProperty("ownedUniqueCards").GetInt32());

        var a4b = summary.Single(s => s.GetProperty("setCode").GetString() == "a4b");
        Assert.Equal(1, a4b.GetProperty("ownedUniqueCards").GetInt32());
    }

    [Fact]
    public async Task Summary_CountsBothPrintsOfACardReprintedWithinItsOwnSet()
    {
        // a1-010 and a1-011 are the same real-world card, both printed within set "a1" (e.g.
        // Promo-B's Zygarde ex, reprinted as pb-053/pb-055). Owning either must count as 2
        // toward a1's ownedUniqueCards, not 1 — the UI's denominator is the raw per-print catalog
        // count (2 here), and both prints already show as owned via GetEquivalentIds, so capping
        // this at "+1 per set" would make the set's completion forever one short of its own total.
        using var factory = SameSetLinkedCardsTestFactory.Create(fixture);
        var client = await factory.CreateAuthenticatedClientAsync();

        await client.PutAsJsonAsync("/api/collection/a1-010", new { ownedCount = 1 });

        var summary = await client.GetFromJsonAsync<List<JsonElement>>("/api/collection/summary") ?? [];

        var a1 = summary.Single(s => s.GetProperty("setCode").GetString() == "a1");
        Assert.Equal(2, a1.GetProperty("ownedUniqueCards").GetInt32());
    }
}
