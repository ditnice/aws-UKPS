import { array, text } from 'payload/shared'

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
import { isAllowedLinkUrl } from '@/payload/linkUrl'
import { validateTableRows } from '@/payload/tableValidation'

import type { Block, TextField } from 'payload'

function linkUrlField({ name, required }: { name: string; required: boolean }): TextField {
  return {
    name,
    type: 'text',
    required,
    label: 'Link URL',
    admin: {
      description:
        'A path on this site, e.g. /about-us, or a full URL, e.g. https://www.nice.org.uk',
    },
    validate: (value: string | null | undefined, options: Parameters<typeof text>[1]) => {
      const result = text(value, options)
      if (result !== true || !value) return result
      return (
        isAllowedLinkUrl(value) ||
        'Enter a path starting with / or a full URL starting with https://, http://, mailto: or tel:'
      )
    },
  } as TextField
}

const cards: Block = {
  slug: 'cards',
  labels: { singular: 'Cards', plural: 'Cards' },
  fields: [
    {
      name: 'items',
      type: 'array',
      required: true,
      labels: { singular: 'Card', plural: 'Cards' },
      fields: [
        { name: 'heading', type: 'text', required: true },
        { name: 'summary', type: 'textarea', required: true },
        linkUrlField({ name: 'url', required: false }),
        { name: 'tag', type: 'text' },
      ],
    },
  ],
}

const panel: Block = {
  slug: 'panel',
  fields: [
    { name: 'heading', type: 'text', required: true },
    { name: 'body', type: 'textarea', required: true },
    {
      name: 'variant',
      type: 'select',
      defaultValue: 'default',
      options: [...panelVariants],
    },
  ],
}

const actionBanner: Block = {
  slug: 'actionBanner',
  fields: [
    { name: 'heading', type: 'text', required: true },
    { name: 'body', type: 'textarea', required: true },
    { name: 'buttonLabel', type: 'text', required: true },
    linkUrlField({ name: 'buttonUrl', required: true }),
    {
      name: 'variant',
      type: 'select',
      defaultValue: 'default',
      options: [...actionBannerVariants],
    },
  ],
}

const alert: Block = {
  slug: 'alert',
  fields: [
    { name: 'heading', type: 'text', required: true },
    { name: 'body', type: 'textarea', required: true },
    {
      name: 'type',
      type: 'select',
      defaultValue: 'info',
      options: [...alertTypes],
    },
  ],
}

const table: Block = {
  slug: 'table',
  fields: [
    {
      name: 'caption',
      type: 'text',
      required: true,
      admin: { description: 'Shown above the table and announced by screen readers.' },
    },
    {
      name: 'columns',
      type: 'array',
      required: true,
      fields: [{ name: 'heading', type: 'text', required: true }],
    },
    {
      name: 'rows',
      type: 'array',
      required: true,
      admin: { description: 'Each row needs one cell for each column. Cells can be left blank.' },
      validate: (value, options) => {
        const result = array(value, options)
        if (result !== true) return result
        const { columns } = options.siblingData as { columns?: unknown }
        return validateTableRows(columns, value)
      },
      fields: [
        {
          name: 'cells',
          type: 'array',
          required: true,
          fields: [{ name: 'text', type: 'text' }],
        },
      ],
    },
  ],
}

const button: Block = {
  slug: 'button',
  fields: [
    { name: 'label', type: 'text', required: true },
    linkUrlField({ name: 'url', required: true }),
    {
      name: 'variant',
      type: 'select',
      defaultValue: 'primary',
      options: [...buttonVariants],
    },
  ],
}

const tag: Block = {
  slug: 'tag',
  fields: [
    { name: 'text', type: 'text', required: true },
    {
      name: 'colour',
      type: 'select',
      defaultValue: 'grey',
      options: [...tagColours],
    },
  ],
}

const badge: Block = {
  slug: 'badge',
  fields: [
    { name: 'text', type: 'text', required: true },
    {
      name: 'colour',
      type: 'select',
      defaultValue: 'blue',
      options: [...badgeColours],
    },
    { name: 'large', type: 'checkbox', defaultValue: false },
  ],
}

const fullBleed: Block = {
  slug: 'fullBleed',
  labels: { singular: 'Full bleed section', plural: 'Full bleed sections' },
  fields: [
    { name: 'heading', type: 'text', required: true },
    { name: 'body', type: 'textarea', required: true },
    {
      name: 'variant',
      type: 'select',
      defaultValue: 'light',
      options: [...fullBleedVariants],
    },
    {
      name: 'padding',
      type: 'select',
      defaultValue: 'medium',
      options: [...fullBleedPaddings],
    },
  ],
}

export const contentBlocks: Block[] = [
  cards,
  panel,
  actionBanner,
  alert,
  table,
  button,
  tag,
  badge,
  fullBleed,
]
