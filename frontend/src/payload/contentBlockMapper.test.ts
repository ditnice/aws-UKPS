import { describe, expect, it } from 'vitest'

import { mapContentBlock as mapTypedBlock, type UnmappedBlock } from './contentBlockMapper'

// Tests pass blocks that the parameter type would reject, such as unknown block types.
const mapContentBlock = (block: Record<string, unknown>) => mapTypedBlock(block as UnmappedBlock)

const text = { heading: 'Heading', body: 'Body' }
const card = { heading: 'Card', summary: 'Summary' }
const banner = { blockType: 'actionBanner', ...text, buttonLabel: 'Go', buttonUrl: '/go' }
const table = {
  blockType: 'table',
  caption: 'Caption',
  columns: [{ heading: 'A' }, { heading: 'B' }],
  rows: [{ cells: [{ text: '1' }, { text: null }] }],
}

describe('mapContentBlock', () => {
  it.each([
    [
      { blockType: 'cards', items: [{ ...card, id: 'c1', url: '/page', tag: 'New' }] },
      { blockType: 'cards', items: [{ ...card, url: '/page', tag: 'New' }] },
    ],
    [
      { blockType: 'panel', ...text, variant: 'impact' },
      { blockType: 'panel', ...text, variant: 'impact' },
    ],
    [
      { ...banner, variant: 'subtle' },
      { ...banner, variant: 'subtle' },
    ],
    [
      { blockType: 'alert', ...text, type: 'caution' },
      { blockType: 'alert', ...text, type: 'caution' },
    ],
    [table, { blockType: 'table', caption: 'Caption', columns: ['A', 'B'], rows: [['1', '']] }],
    [
      { blockType: 'button', label: 'Go', url: '/go', variant: 'cta' },
      { blockType: 'button', label: 'Go', url: '/go', variant: 'cta' },
    ],
    [
      { blockType: 'tag', text: 'New', colour: 'green' },
      { blockType: 'tag', text: 'New', colour: 'green' },
    ],
    [
      { blockType: 'badge', text: 'Urgent', colour: 'bright-purple', large: true },
      { blockType: 'badge', text: 'Urgent', colour: 'bright-purple', large: true },
    ],
    [
      { blockType: 'fullBleed', ...text, variant: 'dark', padding: 'large' },
      { blockType: 'fullBleed', ...text, variant: 'dark', padding: 'large' },
    ],
  ])('maps a valid $blockType block', (block, expected) => {
    expect(mapContentBlock({ ...block, id: 'b1' })).toEqual({ ...expected, id: 'b1' })
  })

  it.each([
    [{ blockType: 'panel', ...text }, { variant: 'default' }],
    [banner, { variant: 'default' }],
    [{ blockType: 'alert', ...text, type: 'unexpected' }, { type: 'info' }],
    [{ blockType: 'button', label: 'Go', url: '/go', variant: null }, { variant: 'primary' }],
    [{ blockType: 'tag', text: 'New', colour: 'pink' }, { colour: 'grey' }],
    [
      { blockType: 'fullBleed', ...text },
      { variant: 'light', padding: 'medium' },
    ],
    [
      { blockType: 'badge', text: 'Urgent', large: null },
      { colour: 'blue', large: false },
    ],
  ])('uses default options for $blockType when unset or unknown', (block, expected) => {
    expect(mapContentBlock(block)).toMatchObject(expected)
  })

  it.each([
    [{ blockType: 'unknown', ...text }],
    [{ blockType: 'cards', items: null }],
    [{ blockType: 'cards', items: [card, null] }],
    [{ blockType: 'cards', items: [{ heading: 'No summary' }] }],
    [{ blockType: 'panel', heading: 'No body' }],
    [{ ...banner, buttonLabel: null }],
    [{ ...banner, buttonUrl: 'javascript:alert(1)' }],
    [{ ...table, caption: null }],
    [{ ...table, columns: [{ heading: null }] }],
    [{ ...table, rows: [{ cells: [{ text: 'Too few' }] }] }],
    [{ blockType: 'button', label: 'Go', url: 'javascript:alert(1)' }],
    [{ blockType: 'button', url: '/go' }],
    [{ blockType: 'tag' }],
    [{ blockType: 'badge' }],
  ])('returns null for a malformed or unknown block: %j', (block) => {
    expect(mapContentBlock(block)).toBeNull()
  })

  it('keeps a card but drops its link when the URL is not allowed', () => {
    const block = { blockType: 'cards', items: [{ ...card, url: 'javascript:alert(1)' }] }

    expect(mapContentBlock(block)).toMatchObject({ items: [{ ...card, url: undefined }] })
  })
})
