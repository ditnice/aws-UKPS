import type { SitePageBlock } from '@/payload/DefaultPages'

type BlocksByType = {
  [Type in SitePageBlock['blockType']]: Extract<SitePageBlock, { blockType: Type }>[]
}

const body = 'This is some example text.\n\n- First item\n- Second item'

// Keyed by type so that adding a block to Payload without an example here is a type error.
const blocksByType: BlocksByType = {
  textSection: [
    { blockType: 'textSection', heading: 'Text section', body },
    {
      blockType: 'textSection',
      heading: 'Text section: home standard',
      body,
      variant: 'homeStandard',
    },
  ],
  tabs: [
    {
      blockType: 'tabs',
      tabs: [
        { title: 'First tab', body: 'Content of the first tab.' },
        { title: 'Second tab', body: 'Content of the second tab.' },
      ],
    },
  ],
  accordion: [
    {
      blockType: 'accordion',
      items: [
        { title: 'First accordion item', body: 'Content of the first item.' },
        { title: 'Second accordion item', body: 'Content of the second item.' },
      ],
    },
  ],
  columnList: ([2, 3] as const).map((columns) => ({
    blockType: 'columnList',
    heading: `Column list: ${columns} columns`,
    columns,
    items: ['One', 'Two', 'Three', 'Four', 'Five', 'Six'].map((text) => ({ text })),
  })),
  cards: [
    {
      blockType: 'cards',
      items: [
        {
          heading: 'Card with a link and tag',
          summary: 'The heading links to another page.',
          url: '/',
          tag: 'New',
        },
        { heading: 'Card without a link', summary: 'The link and tag are optional.' },
      ],
    },
  ],
  panel: (['default', 'primary', 'impact'] as const).map((variant) => ({
    blockType: 'panel',
    heading: `Panel: ${variant}`,
    body,
    variant,
  })),
  actionBanner: (['default', 'subtle'] as const).map((variant) => ({
    blockType: 'actionBanner',
    heading: `Action banner: ${variant}`,
    body: 'This is some example text.',
    buttonLabel: 'Go to the home page',
    buttonUrl: '/',
    variant,
  })),
  alert: (['info', 'caution', 'error', 'success'] as const).map((type) => ({
    blockType: 'alert',
    heading: `Alert: ${type}`,
    body: 'This is some example text.',
    type,
  })),
  table: [
    {
      blockType: 'table',
      caption: 'Example table',
      columns: ['Event', 'Date'],
      rows: [
        ['Launch', '1 May 2027'],
        ['Review', '1 November 2027'],
      ],
    },
  ],
  button: (['cta', 'primary', 'secondary'] as const).map((variant) => ({
    blockType: 'button',
    label: `Button: ${variant}`,
    url: '/',
    variant,
  })),
  tag: (
    ['grey', 'green', 'teal', 'blue', 'purple', 'magenta', 'red', 'orange', 'yellow'] as const
  ).map((colour) => ({ blockType: 'tag', text: `Tag: ${colour}`, colour })),
  badge: [false, true].flatMap((large) =>
    (['blue', 'purple', 'bright-purple', 'red', 'green', 'black', 'grey'] as const).map(
      (colour) => ({
        blockType: 'badge' as const,
        text: `Badge: ${colour}${large ? ' (large)' : ''}`,
        colour,
        large,
      }),
    ),
  ),
  fullBleed: (['light', 'dark', 'transparent'] as const).map((variant) => ({
    blockType: 'fullBleed',
    heading: `Full bleed: ${variant}`,
    body,
    variant,
    padding: 'small',
  })),
}

export const exampleBlocks: SitePageBlock[] = Object.values(blocksByType).flat()
