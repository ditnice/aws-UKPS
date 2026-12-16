import { Fragment } from 'react'

import styles from './BreakableEmail.module.scss'

/** An email address for a table cell, which wraps at sensible points rather than widening it. */
export const BreakableEmail = ({ email }: { email: string }) => {
  const at = email.indexOf('@')
  const domainParts = email.slice(at + 1).split('.')
  return (
    <span className={styles.email}>
      {email.slice(0, at + 1)}
      {domainParts.map((part, index) => (
        <Fragment key={index}>
          <wbr />
          {index > 0 && '.'}
          {part}
        </Fragment>
      ))}
    </span>
  )
}
