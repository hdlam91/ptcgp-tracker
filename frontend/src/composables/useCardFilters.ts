import type { ComputedRef, Ref } from 'vue'
import type { AbilityFilter, CardTypeFilter, EnergyType, EvolutionFilter, FilterOption } from '@/lib/cardMetadata'
import type { CardCatalogEntry, ExpansionEntry } from '@/types/catalog'
import { computed, ref, watch } from 'vue'
import { useCardCatalog } from '@/composables/useCardCatalog'
import { i18n } from '@/i18n'
import {
  ABILITY_OPTIONS,

  CARD_TYPE_OPTIONS,

  ENERGY_TYPES,

  EVOLUTION_OPTIONS,

  matchesAbility,
  matchesCardType,
  matchesEvolution,
} from '@/lib/cardMetadata'

export type OwnershipFilter = 'all' | 'owned' | 'missing'
export type PackOption = ExpansionEntry['packs'][number]

type Rarity = CardCatalogEntry['rarity']
// Shiny cards carry a ☆/☆☆/☆☆☆ rarity in the dataset but are their own collecting goal (see
// useRarityGroups). Each star tier's shiny cards get their own synthetic option — "☆ Shiny" is
// a different filter than "☆☆ Shiny" — rather than lumping every shiny card together. This
// string is an internal id only; RarityIcon/RaritySelect render it as icons, never as text.
export type RarityFilter = Rarity | `${'☆' | '☆☆' | '☆☆☆'} Shiny`
export function shinyRarityLabel(rarity: '☆' | '☆☆' | '☆☆☆'): RarityFilter {
  return `${rarity} Shiny`
}

const DIAMOND_TIERS: Record<string, number> = { '◊': 1, '◊◊': 2, '◊◊◊': 3, '◊◊◊◊': 4 }
const STAR_TIERS: Record<string, number> = { '☆': 1, '☆☆': 2, '☆☆☆': 3 }

/** Plain-English name for a rarity filter value, for accessible labels — never shown as visible text. */
export function rarityFilterLabel(rarity: RarityFilter | ''): string {
  if (rarity === '')
    return i18n.global.t('cards.filters.anyRarity')
  if (rarity === 'Crown Rare' || rarity === 'Promo')
    return rarity
  // "???" is the game's own name for it, but reading three question marks aloud says nothing.
  if (rarity === '???')
    return i18n.global.t('cards.filters.secretRarity')
  if (rarity.endsWith(' Shiny')) {
    const n = STAR_TIERS[rarity.slice(0, -' Shiny'.length)] ?? 1
    return i18n.global.t('cards.filters.shinyCount', { n }, n)
  }
  if (rarity in DIAMOND_TIERS)
    return i18n.global.t('cards.filters.diamondCount', { n: DIAMOND_TIERS[rarity] }, DIAMOND_TIERS[rarity])
  const n = STAR_TIERS[rarity] ?? 1
  return i18n.global.t('cards.filters.starCount', { n }, n)
}

// Canonical order: all diamond tiers, then all star tiers, then all shiny tiers (grouped
// together rather than interleaved with their non-shiny counterpart), then crown/promo. Used
// for the rarity filter dropdown, and anywhere else that lists a mix of rarities together (e.g.
// a card's other prints).
const DIAMOND_ORDER: Rarity[] = ['◊', '◊◊', '◊◊◊', '◊◊◊◊']
const STAR_ORDER: Rarity[] = ['☆', '☆☆', '☆☆☆']
const TAIL_ORDER: Rarity[] = ['Crown Rare', '???', 'Promo']
const RARITY_FILTER_ORDER: RarityFilter[] = [
  ...DIAMOND_ORDER,
  ...STAR_ORDER,
  ...STAR_ORDER.map(rarity => shinyRarityLabel(rarity as '☆' | '☆☆' | '☆☆☆')),
  ...TAIL_ORDER,
]

export function compareRarityFilters(a: RarityFilter, b: RarityFilter): number {
  return RARITY_FILTER_ORDER.indexOf(a) - RARITY_FILTER_ORDER.indexOf(b)
}

/**
 * Search (name, number, attack/ability names and effect text) plus set, pack, rarity,
 * card type, Pokémon type, evolution stage, ability, move type, and ownership filtering over a
 * list of catalog cards. Works the same whether `cards` is scoped to one set (the
 * set filter then has nothing to show, per `setOptions.length <= 1`) or spans the
 * whole catalog. `getOwnedCount` is only consulted when an ownership filter is
 * active, so it can be omitted on read-only views that have no ownership state.
 */
export function useCardFilters(
  cards: Ref<CardCatalogEntry[]> | ComputedRef<CardCatalogEntry[]>,
  getOwnedCount?: (cardId: string) => number,
) {
  const { getExpansions, getExpansion, getMeta } = useCardCatalog()

  const search = ref('')
  const setCode = ref('')
  const rarity = ref<RarityFilter | ''>('')
  const pack = ref('')
  const ownership = ref<OwnershipFilter>('all')
  const cardType = ref<CardTypeFilter | ''>('')
  const pokemonType = ref<EnergyType | ''>('')
  const evolution = ref<EvolutionFilter | ''>('')
  const ability = ref<AbilityFilter | ''>('')
  const moveType = ref<EnergyType | ''>('')

  const setOptions = computed(() => {
    const present = new Set(cards.value.map(card => card.set_code))
    return getExpansions().filter(expansion => present.has(expansion.id))
  })

  const rarityOptions = computed(() => {
    const nonShinyPresent = new Set(cards.value.filter(card => !card.shiny).map(card => card.rarity))
    const shinyPresent = new Set(cards.value.filter(card => card.shiny).map(card => card.rarity))

    const diamonds = DIAMOND_ORDER.filter(r => nonShinyPresent.has(r))
    const stars = STAR_ORDER.filter(r => nonShinyPresent.has(r))
    const shinies = STAR_ORDER.filter(r => shinyPresent.has(r)).map(r => shinyRarityLabel(r as '☆' | '☆☆' | '☆☆☆'))
    const tail = TAIL_ORDER.filter(r => nonShinyPresent.has(r))

    return [...diamonds, ...stars, ...shinies, ...tail]
  })

  // The pack dropdown is only meaningful once exactly one set is in view —
  // either because the set filter picked one, or because the incoming card
  // list already happens to be scoped to a single set (e.g. a set's own page).
  const packSetCode = computed(() => {
    if (setCode.value)
      return setCode.value
    const codes = new Set(cards.value.map(card => card.set_code))
    return codes.size === 1 ? [...codes][0] : undefined
  })

  const packOptions = computed<PackOption[]>(() => {
    if (!packSetCode.value)
      return []
    const expansion = getExpansion(packSetCode.value)
    if (!expansion)
      return []

    const present = new Set(
      cards.value
        .filter(card => card.set_code === packSetCode.value)
        .map(card => card.pack)
        .filter((p): p is string => !!p),
    )
    return expansion.packs.filter(pack => present.has(pack.name))
  })

  // Like the rarity dropdown, each metadata dropdown only offers values that exist
  // in the cards in view, so a set with no Stadiums doesn't list "Stadium".
  const advancedOptions = computed(() => {
    const metas = cards.value.flatMap((card) => {
      const meta = getMeta(card.id)
      return meta ? [meta] : []
    })
    const energyOptions = (present: Set<EnergyType>): FilterOption<EnergyType>[] =>
      ENERGY_TYPES.filter(type => present.has(type)).map(type => ({ value: type, label: type }))

    return {
      cardTypes: CARD_TYPE_OPTIONS.filter(option => metas.some(meta => matchesCardType(meta, option.value))),
      pokemonTypes: energyOptions(new Set(metas.flatMap(meta => (meta.pokemonType ? [meta.pokemonType] : [])))),
      evolutions: EVOLUTION_OPTIONS.filter(option => metas.some(meta => matchesEvolution(meta, option.value))),
      abilities: metas.some(meta => meta.isPokemon) ? ABILITY_OPTIONS : [],
      moveTypes: energyOptions(new Set(metas.flatMap(meta => meta.moveTypes))),
    }
  })

  const filteredCards = computed(() => {
    const term = search.value.trim().toLowerCase()
    return cards.value.filter((card) => {
      const meta = getMeta(card.id)
      if (
        term
        && !card.name.toLowerCase().includes(term)
        && !card.id.toLowerCase().includes(term)
        && !meta?.searchText.includes(term)
      ) {
        return false
      }
      if (setCode.value && card.set_code !== setCode.value) {
        return false
      }
      if (rarity.value.endsWith(' Shiny')) {
        if (!card.shiny || rarity.value !== shinyRarityLabel(card.rarity as '☆' | '☆☆' | '☆☆☆'))
          return false
      }
      else if (rarity.value !== '' && (card.rarity !== rarity.value || card.shiny)) {
        return false
      }
      if (pack.value && card.pack !== pack.value) {
        return false
      }
      if (cardType.value && !(meta && matchesCardType(meta, cardType.value)))
        return false
      if (pokemonType.value && meta?.pokemonType !== pokemonType.value)
        return false
      if (evolution.value && !(meta && matchesEvolution(meta, evolution.value)))
        return false
      if (ability.value && !(meta && matchesAbility(meta, ability.value)))
        return false
      if (moveType.value && !meta?.moveTypes.includes(moveType.value))
        return false
      if (ownership.value !== 'all' && getOwnedCount) {
        const owned = getOwnedCount(card.id) > 0
        if (ownership.value === 'owned' && !owned)
          return false
        if (ownership.value === 'missing' && owned)
          return false
      }
      return true
    })
  })

  const hasActiveFilters = computed(() =>
    search.value !== '' || setCode.value !== '' || rarity.value !== '' || pack.value !== '' || ownership.value !== 'all'
    || cardType.value !== '' || pokemonType.value !== '' || evolution.value !== '' || ability.value !== '' || moveType.value !== '')

  function resetFilters() {
    search.value = ''
    setCode.value = ''
    rarity.value = ''
    pack.value = ''
    ownership.value = 'all'
    cardType.value = ''
    pokemonType.value = ''
    evolution.value = ''
    ability.value = ''
    moveType.value = ''
  }

  // Changing the set invalidates whatever pack was selected for the old set.
  watch(setCode, () => {
    pack.value = ''
  })

  return {
    search,
    setCode,
    rarity,
    pack,
    ownership,
    cardType,
    pokemonType,
    evolution,
    ability,
    moveType,
    advancedOptions,
    setOptions,
    rarityOptions,
    packOptions,
    filteredCards,
    hasActiveFilters,
    resetFilters,
  }
}
