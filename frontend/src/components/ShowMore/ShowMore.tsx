'use client'

import clsx from 'clsx'
import { useEffect, useId, useRef, useState } from 'react'

import { Button } from '@/components/Button/Button'

import styles from './ShowMore.module.scss'

import type { ComponentPropsWithoutRef, CSSProperties, ReactNode } from 'react'

export type ShowMoreProps = ComponentPropsWithoutRef<'div'> & {
  children: ReactNode
  lines?: number
  /** Tells the buttons apart for screen readers when a page has several, e.g. "for record 123". */
  visuallyHiddenText?: string
}

export function ShowMore({
  children,
  className,
  lines = 6,
  visuallyHiddenText,
  ...rest
}: ShowMoreProps) {
  const [isExpanded, setIsExpanded] = useState(false)
  const [isOverflowing, setIsOverflowing] = useState(false)
  const textRef = useRef<HTMLDivElement>(null)
  const textId = useId()

  useEffect(() => {
    const element = textRef.current
    if (!element) return

    const measure = () => {
      if (!isExpanded) setIsOverflowing(element.scrollHeight > element.clientHeight)
    }

    measure()
    const observer = new ResizeObserver(measure)
    observer.observe(element)

    return () => observer.disconnect()
  }, [isExpanded])

  return (
    <div className={className} {...rest}>
      <div
        ref={textRef}
        id={textId}
        className={clsx(!isExpanded && styles.clamped)}
        style={{ '--show-more-lines': lines } as CSSProperties}
      >
        {children}
      </div>
      {(isOverflowing || isExpanded) && (
        <Button
          variant="link"
          buttonType="button"
          aria-expanded={isExpanded}
          aria-controls={textId}
          onClick={() => setIsExpanded(!isExpanded)}
        >
          {isExpanded ? 'Show less' : 'Show more'}
          {visuallyHiddenText && (
            <>
              {' '}
              <span className="visually-hidden">{visuallyHiddenText}</span>
            </>
          )}
        </Button>
      )}
    </div>
  )
}
