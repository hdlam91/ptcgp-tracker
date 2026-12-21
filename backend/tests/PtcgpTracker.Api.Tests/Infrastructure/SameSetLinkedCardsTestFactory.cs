using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PtcgpTracker.Api.CardData;

namespace PtcgpTracker.Api.Tests.Infrastructure;

/// <summary>
/// A factory override whose catalog includes a1-010 / a1-011 — two prints of the same
/// real-world card (per <see cref="CardEquivalenceGrouping"/>) released within the SAME set,
/// unlike <see cref="LinkedCardsTestFactory"/>'s cross-set pair.
/// </summary>
internal static class SameSetLinkedCardsTestFactory
{
    public static WebApplicationFactory<Program> Create(PostgresApiFixture fixture) =>
        fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<ICardCatalogProvider>();
            services.RemoveAll<ICardCatalogAdmin>();
            var catalog = new FakeCardCatalogProvider([
                FakeCardCatalogProvider.CardA1_010,
                FakeCardCatalogProvider.CardA1_011,
            ]);
            services.AddSingleton<ICardCatalogProvider>(catalog);
            services.AddSingleton<ICardCatalogAdmin>(catalog);
        }));
}
