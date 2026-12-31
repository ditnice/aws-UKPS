import Link from 'next/link'
import { Fragment } from 'react/jsx-runtime'

import { isAllowedLinkUrl } from '@/payload/linkUrl'

import type { ReactNode } from 'react'

type PlainTextContentProps = {
  text: string
  /** Renders `[label](url)` as links. Only for editor-managed content, never user-submitted text. */
  allowLinks?: boolean
}

type RenderTextProps = {
  text: string
  allowLinks: boolean
}

// The URL may contain one level of brackets, e.g. /wiki/Aspirin_(drug)
const linkPattern = /\[([^[\]]+)\]\(((?:[^()\s]|\([^()\s]*\))+)\)/g

const isExternalUrl = (url: string) => /^https:/i.test(url)

const renderLine = ({ text, allowLinks }: RenderTextProps): ReactNode => {
  if (!allowLinks) return text

  const parts: ReactNode[] = []
  let position = 0

  for (const match of text.matchAll(linkPattern)) {
    const [source, label, url] = match
    if (!label?.trim() || !url || !isAllowedLinkUrl(url)) continue

    parts.push(
      text.slice(position, match.index),
      isExternalUrl(url) ? (
        <a href={url} key={match.index} target="_blank" rel="noopener noreferrer">
          {label} (opens in a new tab)
        </a>
      ) : (
        <Link href={url} key={match.index}>
          {label}
        </Link>
      ),
    )
    position = match.index + source.length
  }

  return [...parts, text.slice(position)]
}

const renderParagraph = ({ text: block, allowLinks }: RenderTextProps) => {
  const lines = block.split('\n')

  return (
    <p>
      {lines.map((line, index) => (
        <span key={`${line}-${index}`}>
          {index > 0 ? <br /> : null}
          {renderLine({ text: line, allowLinks })}
        </span>
      ))}
    </p>
  )
}

export default function PlainTextContent({ text, allowLinks = false }: PlainTextContentProps) {
  const blocks = text
    .split(/\n\s*\n/)
    .map((block) => block.trim())
    .filter(Boolean)

  return blocks.map((block, index) => {
    const lines = block.split('\n').map((line) => line.trim())
    const isList = lines.every((line) => line.startsWith('- '))

    if (isList) {
      return (
        <ul key={`${block}-${index}`}>
          {lines.map((line, lineIndex) => (
            <li key={`${line}-${lineIndex}`}>
              {renderLine({ text: line.replace(/^- /, ''), allowLinks })}
            </li>
          ))}
        </ul>
      )
    }

    return (
      <Fragment key={`${block}-${index}`}>{renderParagraph({ text: block, allowLinks })}</Fragment>
    )
  })
}
