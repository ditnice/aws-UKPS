import clsx from 'clsx'
import Link, { type LinkProps } from 'next/link'

import { Alert as NdsAlert } from '@nice-digital/nds-alert'

import { Button } from '@/components/Button/Button'

import styles from './Alert.module.scss'
import { ShowOnce } from './ShowOnce'

import type { ComponentPropsWithoutRef, ReactNode } from 'react'

export type AlertType = 'info' | 'caution' | 'error' | 'success'

export type AlertProps = Omit<ComponentPropsWithoutRef<'div'>, 'children'> & {
  children: ReactNode
  // Where to go when the alert is dismissed
  dismissHref?: LinkProps['href']
  dismissText?: string
  nonIntrusive?: boolean
  type?: AlertType
  // For banners driven by search parameters: name the parameter(s) that trigger the alert and it
  // is shown only on arrival, so Back, Forward and reload do not repeat it
  showOnce?: string | readonly string[]
}

// nonIntrusive means the screen reader doesn't interrupt itself to read out the alert
// banner (i.e. announced politely). Caution and error alerts by default interrupt the screen reader
const nonIntrusiveByType: Record<AlertType, boolean> = {
  caution: false,
  error: false,
  info: true,
  success: true,
}

export function Alert({
  children,
  className,
  dismissHref,
  dismissText = 'Dismiss',
  nonIntrusive,
  type = 'info',
  showOnce,
  ...rest
}: AlertProps) {
  const alert = (
    <div className={clsx(styles.wrapper, className)}>
      <NdsAlert nonIntrusive={nonIntrusive ?? nonIntrusiveByType[type]} type={type} {...rest}>
        {dismissHref ? (
          <div className={styles.dismissible}>
            <div className={styles.content}>{children}</div>
            <Button
              className={styles.dismiss}
              elementType={Link}
              href={dismissHref}
              variant="secondary"
            >
              {dismissText}
            </Button>
          </div>
        ) : (
          children
        )}
      </NdsAlert>
    </div>
  )

  const params = typeof showOnce === 'string' ? [showOnce] : showOnce
  return params ? <ShowOnce params={params}>{alert}</ShowOnce> : alert
}
