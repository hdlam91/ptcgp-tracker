<script setup lang="ts">
import type { ExpansionEntry } from '@/types/catalog'
import type { SetSummaryResponse } from '@/types/api'
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import PackThumbnail from '@/components/cards/PackThumbnail.vue'
import RarityBadgeRow from '@/components/cards/RarityBadgeRow.vue'
import SetProgressBar from '@/components/cards/SetProgressBar.vue'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { useCardCatalog } from '@/composables/useCardCatalog'
import { useCollection } from '@/composables/useCollection'
import { computeRarityGroups } from '@/composables/useRarityGroups'

const { t } = useI18n()
const { getExpansions, getCardsBySet } = useCardCatalog()
const { getSummary, getOwnedCount, ensureLoaded: ensureCollectionLoaded } = useCollection()

const expansions = getExpansions()
const summaryBySet = ref<Map<string, SetSummaryResponse>>(new Map())
const loading = ref(true)

onMounted(async () => {
  const [summary] = await Promise.all([getSummary(), ensureCollectionLoaded()])
  summaryBySet.value = new Map(summary.map(s => [s.setCode, s]))
  loading.value = false
})

const ownedFor = computed(() => (setCode: string) => summaryBySet.value.get(setCode)?.ownedUniqueCards ?? 0)

// Promo sets are ongoing — Promo-A alone already carries more volume packs than fit in a
// card header, and the dataset adds new ones over time. Cap how many render and summarize
// the rest, rather than letting the row grow unbounded and spill into the next card.
const MAX_VISIBLE_PACKS = 4
function packsToShow(expansion: ExpansionEntry) {
  const withImage = expansion.packs.filter(pack => pack.image)
  return { packs: withImage.slice(0, MAX_VISIBLE_PACKS), overflow: Math.max(0, withImage.length - MAX_VISIBLE_PACKS) }
}

// Diamond/star/crown completion per set, same grouping as the set-detail page's
// rarity panel — recomputed whenever ownedCounts changes (getOwnedCount reads it).
const rarityGroupsFor = computed(() => {
  const map = new Map<string, ReturnType<typeof computeRarityGroups>>()
  for (const expansion of expansions) {
    map.set(expansion.id, computeRarityGroups(getCardsBySet(expansion.id), getOwnedCount))
  }
  return map
})
</script>

<template>
  <div class="mx-auto max-w-7xl p-4 sm:p-6">
    <h1 class="text-2xl font-semibold">
      {{ t('views.collection.title') }}
    </h1>
    <p class="mt-1 text-muted-foreground">
      {{ t('views.collection.subtitle') }}
    </p>

    <div class="mt-6 grid grid-cols-[repeat(auto-fill,minmax(min(100%,23rem),1fr))] gap-4">
      <RouterLink v-for="expansion in expansions" :key="expansion.id" :to="`/sets/${expansion.id}`">
        <Card class="h-full transition-colors hover:bg-accent">
          <CardHeader>
            <div class="flex items-center justify-between gap-3">
              <CardTitle class="text-base">
                {{ expansion.name }}
              </CardTitle>
              <div v-if="packsToShow(expansion).packs.length > 0" class="flex shrink-0 -space-x-4">
                <PackThumbnail
                  v-for="pack in packsToShow(expansion).packs"
                  :key="pack.id"
                  :pack="pack"
                  preview
                  class="h-12 w-12 shrink-0 rounded-md border-2 border-background bg-background"
                />
                <div
                  v-if="packsToShow(expansion).overflow > 0"
                  class="flex h-12 w-12 shrink-0 items-center justify-center rounded-md border-2 border-background bg-muted text-xs font-medium text-muted-foreground"
                  :title="t('views.collection.morePacks', { n: packsToShow(expansion).overflow }, packsToShow(expansion).overflow)"
                >
                  +{{ packsToShow(expansion).overflow }}
                </div>
              </div>
            </div>
          </CardHeader>
          <CardContent class="flex flex-col gap-3">
            <RarityBadgeRow v-if="!loading" :groups="rarityGroupsFor.get(expansion.id) ?? []" />
            <SetProgressBar :owned="loading ? 0 : ownedFor(expansion.id)" :total="expansion.total_cards" />
          </CardContent>
        </Card>
      </RouterLink>
    </div>
  </div>
</template>
