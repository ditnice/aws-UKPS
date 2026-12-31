import type { BadgeColour } from '@/components/Badge/badgeColours'
import type { TagColour } from '@/components/Tag/tagColours'
import type {
  actionBannerVariants,
  alertTypes,
  buttonVariants,
  fullBleedPaddings,
  fullBleedVariants,
  panelVariants,
} from '@/payload/contentBlockOptions'

export type TextSectionLayoutBlock = {
  blockType: 'textSection'
  id?: string
  body: string
  heading: string
  variant?: 'default' | 'homeStandard'
}

export type TabsLayoutBlock = {
  blockType: 'tabs'
  id?: string
  tabs: {
    title: string
    body: string
  }[]
}

export type AccordionLayoutBlock = {
  blockType: 'accordion'
  id?: string
  items: {
    title: string
    body: string
  }[]
}

export type ListLayoutBlock = {
  blockType: 'columnList'
  id?: string
  heading: string
  columns: 2 | 3
  items: {
    text: string
  }[]
}

export type CardsLayoutBlock = {
  blockType: 'cards'
  id?: string
  items: {
    heading: string
    summary: string
    url?: string
    tag?: string
  }[]
}

export type PanelLayoutBlock = {
  blockType: 'panel'
  id?: string
  heading: string
  body: string
  variant: (typeof panelVariants)[number]
}

export type ActionBannerLayoutBlock = {
  blockType: 'actionBanner'
  id?: string
  heading: string
  body: string
  buttonLabel: string
  buttonUrl: string
  variant: (typeof actionBannerVariants)[number]
}

export type AlertLayoutBlock = {
  blockType: 'alert'
  id?: string
  heading: string
  body: string
  type: (typeof alertTypes)[number]
}

export type TableLayoutBlock = {
  blockType: 'table'
  id?: string
  caption: string
  columns: string[]
  rows: string[][]
}

export type ButtonLayoutBlock = {
  blockType: 'button'
  id?: string
  label: string
  url: string
  variant: (typeof buttonVariants)[number]
}

export type TagLayoutBlock = {
  blockType: 'tag'
  id?: string
  text: string
  colour: TagColour
}

export type BadgeLayoutBlock = {
  blockType: 'badge'
  id?: string
  text: string
  colour: BadgeColour
  large: boolean
}

export type FullBleedLayoutBlock = {
  blockType: 'fullBleed'
  id?: string
  heading: string
  body: string
  variant: (typeof fullBleedVariants)[number]
  padding: (typeof fullBleedPaddings)[number]
}

export type ContentBlock =
  | CardsLayoutBlock
  | PanelLayoutBlock
  | ActionBannerLayoutBlock
  | AlertLayoutBlock
  | TableLayoutBlock
  | ButtonLayoutBlock
  | TagLayoutBlock
  | BadgeLayoutBlock
  | FullBleedLayoutBlock

export type MediaAsset = {
  alt: string
  filename?: string
  height: number
  id?: number | string
  url: string
  width: number
}

export type SitePageBlock =
  TextSectionLayoutBlock | TabsLayoutBlock | AccordionLayoutBlock | ListLayoutBlock | ContentBlock

export type SitePageHeader = {
  preheading?: string
  lead?: string
  description?: string
}

export type SitePage = {
  id?: number
  layout: SitePageBlock[]
  pageHeader?: SitePageHeader
  path: string
  slug: string
  title: string
}

// TODO Add Read More Section. Not added as the link block doesn't exist

export const defaultPages: SitePage[] = [
  {
    layout: [
      {
        blockType: 'textSection',
        body: `
UK PharmaScan is a database of information on new medicines, indications, and formulations in the pharmaceutical pipeline. It is the primary source of information used by all of the UK's national horizon scanning organisations, [NHS England](https://www.england.nhs.uk/) and NHS Improvement to enable early engagement in planning and preparing the NHS for the introduction of new medicines, and to support faster NHS adoption. It is populated by companies on a confidential and secure platform.

Early engagement and NHS planning have been shown to improve the speed of medicines uptake. By regularly entering comprehensive information on pipeline medicines into UK PharmaScan, product developers ensure the NHS horizon scanning organisations have the information they need.

Read more about:
[Read access routes in England](https://www.google.com/)
[Read access routes in Scotland and Wales](https://www.google.com/)

There is no charge for pharmaceutical companies to use UK PharmaScan.
`,
        heading: 'What is UK PharmaScan?',
        variant: 'homeStandard',
      },
    ],
    path: '/',
    slug: 'home',
    title: 'UK PharmaScan',
  },
]
