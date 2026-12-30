import { Alert } from '@/components/Alert/Alert'

import { ChangeOrganisationTypeAction } from '../../../_lib/organisationChangeTypeAction'

export type OrganisationChangeConfirmationAlertProps = {
  action: ChangeOrganisationTypeAction
}

export const ConfirmationAlert = ({ action }: OrganisationChangeConfirmationAlertProps) => {
  switch (action) {
    case 'pre-registration':
      return (
        <Alert type="success" showOnce="action">
          <h3>Organisation type request updated</h3>
          <p>We&apos;ve notified the relevant approval body of the request.</p>
        </Alert>
      )
    case 'post-registration':
      return (
        <Alert type="success" showOnce="action">
          <h3>Organisation type updated</h3>
          <p>We&apos;ve notified the champion user of the change to organisation type.</p>
        </Alert>
      )
  }
}
