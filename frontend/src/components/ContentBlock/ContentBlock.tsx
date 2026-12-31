import Link from 'next/link'

import { Card } from '@nice-digital/nds-card'
import { Container } from '@nice-digital/nds-container'
import { FullBleed } from '@nice-digital/nds-full-bleed'
import { Panel } from '@nice-digital/nds-panel'

import { ActionBanner } from '@/components/ActionBanner/ActionBanner'
import { Alert } from '@/components/Alert/Alert'
import { Badge } from '@/components/Badge/Badge'
import { Button } from '@/components/Button/Button'
import PlainTextContent from '@/components/PlainText/PlainTextContent'
import { Table } from '@/components/Table/Table'
import { Tag } from '@/components/Tag/Tag'
import type { ContentBlock as ContentBlockData } from '@/payload/DefaultPages'

type ContentBlockProps = {
  block: ContentBlockData
  /** Unique on the page. Used to label sections by their heading. */
  id: string
}

/** Renders a design system block that editors can add to a page. */
export function ContentBlock({ block, id }: ContentBlockProps) {
  const headingId = `${id}-heading`

  switch (block.blockType) {
    case 'cards':
      return (
        <ul className="list--unstyled">
          {block.items.map((item, index) => (
            <li key={index}>
              <Card
                headingLevel={2}
                headingText={item.heading}
                link={
                  item.url
                    ? { destination: item.url, elementType: Link, method: 'href' }
                    : undefined
                }
                metadata={
                  item.tag ? [{ label: 'Tag', value: <Tag flush>{item.tag}</Tag> }] : undefined
                }
                summary={item.summary}
              />
            </li>
          ))}
        </ul>
      )

    case 'panel':
      return (
        <Panel variant={block.variant === 'default' ? undefined : block.variant}>
          <h2>{block.heading}</h2>
          <PlainTextContent allowLinks text={block.body} />
        </Panel>
      )

    case 'actionBanner':
      return (
        <ActionBanner
          cta={
            <Button
              elementType={Link}
              href={block.buttonUrl}
              variant={block.variant === 'default' ? 'cta' : 'primary'}
            >
              {block.buttonLabel}
            </Button>
          }
          title={block.heading}
          variant={block.variant}
        >
          <PlainTextContent allowLinks text={block.body} />
        </ActionBanner>
      )

    case 'alert':
      // Always non-intrusive: this is page content, not a response to something the user did.
      return (
        <Alert nonIntrusive type={block.type}>
          <h2 className="h4">{block.heading}</h2>
          <PlainTextContent allowLinks text={block.body} />
        </Alert>
      )

    case 'table':
      return (
        <Table columnWidth="content">
          <caption>{block.caption}</caption>
          <thead>
            <tr>
              {block.columns.map((column, index) => (
                <th key={index} scope="col">
                  {column}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {block.rows.map((row, rowIndex) => (
              <tr key={rowIndex}>
                {row.map((cell, cellIndex) => (
                  <td key={cellIndex}>{cell}</td>
                ))}
              </tr>
            ))}
          </tbody>
        </Table>
      )

    case 'button':
      return (
        <p>
          <Button elementType={Link} href={block.url} variant={block.variant}>
            {block.label}
          </Button>
        </p>
      )

    case 'tag':
      return (
        <p>
          <Tag colour={block.colour} flush>
            {block.text}
          </Tag>
        </p>
      )

    case 'badge':
      return (
        <p>
          <Badge colour={block.colour} large={block.large}>
            {block.text}
          </Badge>
        </p>
      )

    case 'fullBleed':
      return (
        <FullBleed padding={block.padding} variant={block.variant}>
          <Container>
            <section aria-labelledby={headingId}>
              <h2 id={headingId}>{block.heading}</h2>
              <PlainTextContent allowLinks text={block.body} />
            </section>
          </Container>
        </FullBleed>
      )

    default:
      // A type error here means a block type is not rendered.
      block satisfies never
      return null
  }
}
