import clsx from 'clsx'
import { Children, cloneElement, isValidElement } from 'react'

import styles from './SummaryList.module.scss'

import type { ReactElement, ReactNode } from 'react'

export type SummaryListActionProps = {
  children: ReactNode
  href: string
  visuallyHiddenText: string
}

type ValidSummaryListAction = ReactElement<SummaryListActionProps> | boolean | null | undefined

export type SummaryListRowProps = {
  children?: ValidSummaryListAction | readonly ValidSummaryListAction[]
  label: ReactNode
  /** Regular weight instead of bold, for a label that is a message rather than a field name. */
  plainLabel?: boolean
  /** Shown at the right of the value cell, e.g. a "Hidden" tag. */
  tag?: ReactNode
  /** A second value cell after the first, for comparing two values, such as current and updated. */
  secondValue?: ReactNode
  value: ReactNode
}

type InternalSummaryListRowProps = SummaryListRowProps & {
  listHasActions?: boolean
  variant?: SummaryListVariant
}

type ValidSummaryListRow = ReactElement<InternalSummaryListRowProps> | boolean | null | undefined

type SummaryListProps = {
  children: ValidSummaryListRow | readonly ValidSummaryListRow[]
  className?: string
  title?: ReactNode
  /** Defaults to 4. */
  titleHeadingLevel?: 2 | 3 | 4 | 5 | 6
  variant?: SummaryListVariant
}

type SummaryListVariant = 'default' | 'two-column' | 'wide-value' | 'comparison'

export function SummaryListAction({ children, href, visuallyHiddenText }: SummaryListActionProps) {
  const accessibleName = `${children} ${visuallyHiddenText}`

  return (
    <a aria-label={accessibleName} href={href}>
      {children}
      <span className="visually-hidden">{visuallyHiddenText}</span>
    </a>
  )
}

export function SummaryListRow({
  children,
  label,
  plainLabel = false,
  tag,
  secondValue,
  listHasActions = false,
  variant = 'default',
  value,
}: InternalSummaryListRowProps) {
  const actions = Children.toArray(children).filter(
    (child): child is ReactElement<SummaryListActionProps> => isValidElement(child),
  )
  const rowClassName = clsx(
    styles['summary-list__row'],
    listHasActions &&
      actions.length === 0 &&
      variant !== 'two-column' &&
      styles['summary-list__row--no-actions'],
  )

  return (
    <div className={rowClassName}>
      <dt
        className={clsx(
          styles['summary-list__key'],
          plainLabel && styles['summary-list__key--plain'],
        )}
      >
        {label}
      </dt>
      <dd className={styles['summary-list__value']}>
        {tag ? (
          <div className={styles['summary-list__value-with-tag']}>
            <div className={styles['summary-list__value-content']}>{value}</div>
            {tag}
          </div>
        ) : (
          value
        )}
      </dd>
      {secondValue !== undefined && (
        <dd className={styles['summary-list__value']}>{secondValue}</dd>
      )}
      {actions.length > 0 && (
        <dd className={styles['summary-list__actions']}>
          {actions.length === 1 ? (
            actions[0]
          ) : (
            <ul className={styles['summary-list__actions-list']}>
              {actions.map((action) => (
                <li className={styles['summary-list__actions-list-item']} key={action.key}>
                  {action}
                </li>
              ))}
            </ul>
          )}
        </dd>
      )}
    </div>
  )
}

export function SummaryList({
  children,
  className,
  title,
  titleHeadingLevel = 4,
  variant = 'default',
}: SummaryListProps) {
  const rows = Children.toArray(children).filter(
    (child): child is ReactElement<InternalSummaryListRowProps> => isValidElement(child),
  )
  const hasActions = rows.some((row) => Children.toArray(row.props.children).length > 0)
  const rootClassName = clsx(
    styles['summary-list'],
    variant === 'two-column' && styles['summary-list--two-column'],
    variant === 'wide-value' && styles['summary-list--wide-value'],
    variant === 'comparison' && styles['summary-list--comparison'],
    className,
  )

  const TitleHeading = `h${titleHeadingLevel}` as const
  const list = (
    <dl className={rootClassName} data-component="summary-list">
      {rows.map((row) => cloneElement(row, { listHasActions: hasActions, variant }))}
    </dl>
  )

  if (!title) {
    return list
  }

  return (
    <>
      <TitleHeading className={styles['summary-list__title']}>{title}</TitleHeading>
      {list}
    </>
  )
}
