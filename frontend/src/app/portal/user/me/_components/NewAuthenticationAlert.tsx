import Link from 'next/link'

import { Alert } from '@/components/Alert/Alert'

import { buildMyDetailsHref } from '../navigation'

export const NewAuthenticationAlert = () => {
  return (
    <Alert type="caution">
      <h3>If you continue, your current authentication device will be removed</h3>
      <p>
        Setting up a new authentication device will replace your current method and you cannot undo
        this. You can change your authentication device at any time in{' '}
        <Link href={buildMyDetailsHref()}>manage my details</Link>.
      </p>
    </Alert>
  )
}
