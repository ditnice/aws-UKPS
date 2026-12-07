import { Alert } from '@/components/Alert/Alert'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { registrationSubmittedAction } from '../_lib/registrationLinks'

export default async function RegistrationSubmitted({
  searchParams,
}: {
  searchParams: Promise<{ action?: string | string[] }>
}) {
  const { action } = await searchParams

  return (
    <>
      {action === registrationSubmittedAction && (
        <Alert title="Registration request submitted" type="success" showOnce="action">
          <h3>Registration request submitted</h3>
        </Alert>
      )}

      <PageHeader heading="What happens next" />
      <p>We&#39;ll review your registration details:</p>
      <ul>
        <li>treatment medicines organisations are reviewed by ABPI</li>
        <li>preventative vaccines organisations are reviewed by JCVI</li>
        <li>horizon scanning organisations are reviewed by NICE</li>
      </ul>
      <p>If your organisation meets the criteria:</p>
      <ul>
        <li>
          the signing authority will receive an email asking them to digitally sign the UK
          PharmaScan user agreement on behalf of your company
        </li>
        <li>
          once the agreement is signed, the champion user will receive an email to set up their UK
          PharmaScan account
        </li>
        <li>
          the champion user can then create and manage accounts for other users in your organisation
        </li>
      </ul>
      <p>
        If your organisation does not meet the criteria, you&#39;ll receive an email explaining why
        the registration was not approved.
      </p>
    </>
  )
}
