import { badgeColours } from '@/components/Badge/badgeColours'
import { tagColours } from '@/components/Tag/tagColours'
import {
  actionBannerVariants,
  alertTypes,
  buttonVariants,
  fullBleedPaddings,
  fullBleedVariants,
  panelVariants,
} from '@/payload/contentBlockOptions'
import type { ContentBlock } from '@/payload/DefaultPages'
import { isAllowedLinkUrl } from '@/payload/linkUrl'
import type { Page } from '@/payload-types'

type Fields = Record<string, unknown>

/** A block from Payload. Only its type is trusted: drafts can hold missing or invalid fields. */
export type UnmappedBlock = Fields & { blockType: Page['layout'][number]['blockType'] }

const isFields = (value: unknown): value is Fields => typeof value === 'object' && value !== null

function oneOf<const T extends string>(value: unknown, options: readonly T[], fallback: T): T {
  return options.find((option) => option === value) ?? fallback
}

const optionalString = (value: unknown) => (typeof value === 'string' && value ? value : undefined)

const isLinkUrl = (value: unknown): value is string =>
  typeof value === 'string' && isAllowedLinkUrl(value)

/** Maps every item, or returns null if any item is malformed. */
function mapAll<T>(value: unknown, mapItem: (item: Fields) => T | null): T[] | null {
  if (!Array.isArray(value)) return null
  const mapped = value.map((item) => (isFields(item) ? mapItem(item) : null))
  return mapped.every((item) => item !== null) ? mapped : null
}

function mapCard({ heading, summary, url, tag }: Fields) {
  if (typeof heading !== 'string' || typeof summary !== 'string') return null
  return {
    heading,
    summary,
    url: isLinkUrl(url) ? url : undefined,
    tag: optionalString(tag),
  }
}

function mapTable(block: Fields) {
  const { caption } = block
  const columns = mapAll(block.columns, ({ heading }) =>
    typeof heading === 'string' ? heading : null,
  )
  const rows = mapAll(block.rows, ({ cells }) =>
    mapAll(cells, ({ text }) => (typeof text === 'string' ? text : '')),
  )

  if (typeof caption !== 'string' || !columns || !rows) return null
  if (rows.some((row) => row.length !== columns.length)) return null
  return { caption, columns, rows }
}

/** Maps the design system content blocks. Returns null when a block is unknown or malformed. */
export function mapContentBlock(block: UnmappedBlock): ContentBlock | null {
  const { blockType, heading, body } = block
  const id = optionalString(block.id)

  switch (blockType) {
    // SitePageMapper maps these, so any that reach here are malformed.
    case 'textSection':
    case 'tabs':
    case 'accordion':
    case 'columnList':
      return null

    case 'cards': {
      const items = mapAll(block.items, mapCard)
      return items && { blockType, id, items }
    }

    case 'table': {
      const table = mapTable(block)
      return table && { blockType, id, ...table }
    }

    case 'button': {
      const { label, url } = block
      if (typeof label !== 'string' || !isLinkUrl(url)) return null
      const variant = oneOf(block.variant, buttonVariants, 'primary')
      return { blockType, id, label, url, variant }
    }

    case 'tag': {
      const { text } = block
      if (typeof text !== 'string') return null
      const colour = oneOf(block.colour, tagColours, 'grey')
      return { blockType, id, text, colour }
    }

    case 'badge': {
      const { text } = block
      if (typeof text !== 'string') return null
      const colour = oneOf(block.colour, badgeColours, 'blue')
      return { blockType, id, text, colour, large: block.large === true }
    }
  }

  // The remaining blocks all have a heading and body.
  if (typeof heading !== 'string' || typeof body !== 'string') return null

  switch (blockType) {
    case 'panel': {
      const variant = oneOf(block.variant, panelVariants, 'default')
      return { blockType, id, heading, body, variant }
    }

    case 'actionBanner': {
      const { buttonLabel, buttonUrl } = block
      if (typeof buttonLabel !== 'string' || !isLinkUrl(buttonUrl)) return null
      const variant = oneOf(block.variant, actionBannerVariants, 'default')
      return { blockType, id, heading, body, buttonLabel, buttonUrl, variant }
    }

    case 'alert': {
      const type = oneOf(block.type, alertTypes, 'info')
      return { blockType, id, heading, body, type }
    }

    case 'fullBleed': {
      const variant = oneOf(block.variant, fullBleedVariants, 'light')
      const padding = oneOf(block.padding, fullBleedPaddings, 'medium')
      return { blockType, id, heading, body, variant, padding }
    }

    default:
      // A type error here means a block was added to Payload but is not mapped.
      blockType satisfies never
      return null
  }
}
