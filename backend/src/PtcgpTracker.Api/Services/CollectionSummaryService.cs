using PtcgpTracker.Api.CardData;
using PtcgpTracker.Api.Data.Entities;
using PtcgpTracker.Api.Models;

namespace PtcgpTracker.Api.Services;

public class CollectionSummaryService(ICardCatalogProvider catalog)
{
    /// <summary>
    /// Groups a user's collection entries by set_code and counts unique cards owned
    /// and total copies owned. Entries whose cardId isn't in the current catalog
    /// snapshot (a version-drift edge case) are skipped rather than thrown away.
    ///
    /// A stored entry is keyed by its equivalence group's canonical id, but owning it counts
    /// toward every set that has a reprint in that group (e.g. owning a card only ever pulled
    /// from a Deluxe Pack still completes the earlier set it was reprinted from) — so UniqueCards
    /// counts every equivalent id that falls in a given set, not just whether the set appears at
    /// all. That distinction matters when a group has two members in the SAME set (e.g. Promo-B's
    /// Zygarde ex was reprinted under its own set as pb-053/pb-055): counting "+1 per set" would
    /// cap that set's completion one short of its own total_cards, since the UI's denominator is
    /// the raw per-print catalog count and both prints show as owned once either is.
    /// </summary>
    public IReadOnlyList<SetSummaryResponse> Summarize(IEnumerable<CollectionEntry> entries)
    {
        var bySet = new Dictionary<string, (int UniqueCards, int CopiesTotal)>();

        foreach (var entry in entries)
        {
            var setCodesPerEquivalentId = catalog.GetEquivalentIds(entry.CardId)
                .Select(id => catalog.TryGetCard(id, out var card) ? card.SetCode : null)
                .Where(setCode => setCode is not null);

            foreach (var group in setCodesPerEquivalentId.GroupBy(setCode => setCode))
            {
                var current = bySet.GetValueOrDefault(group.Key!);
                bySet[group.Key!] = (current.UniqueCards + group.Count(), current.CopiesTotal + entry.OwnedCount);
            }
        }

        return bySet
            .Select(kv => new SetSummaryResponse(kv.Key, kv.Value.UniqueCards, kv.Value.CopiesTotal))
            .ToList();
    }
}
