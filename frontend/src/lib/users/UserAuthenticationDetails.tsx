import Link from 'next/link'

import type {
  IAuthAppMfaInformation,
  CurrentUserInformationDto,
  ISmsMfaInformation,
} from '@/client/generated'
import { Button } from '@/components/Button/Button'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import {
  SummaryList,
  SummaryListAction,
  SummaryListRow,
} from '@/components/SummaryList/SummaryList'
import { errorMessages } from '@/lib/form/errorMessages'

type UserAuthenticationDetailsProps = {
  currentUser: CurrentUserInformationDto | undefined
  actions?: {
    changePassword?: string
    changeMfa?: {
      primary?: string
      secondary?: string
    }
    addBackupMfa?: string
  }
}

const dateFormatter = new Intl.DateTimeFormat('en-GB', {
  day: 'numeric',
  month: 'long',
  year: 'numeric',
  timeZone: 'Europe/London',
})

const formatAdded = (updatedAt: string | null) =>
  updatedAt ? `Added ${dateFormatter.format(new Date(updatedAt))}` : undefined

const formatAuthAppMfaMethod = (
  authApp: Exclude<IAuthAppMfaInformation, { $type: 'notEnabled' }>,
) => (authApp.$type === 'unknown' ? 'Unknown' : formatAdded(authApp.updatedAt))

const formatSmsMfaMethod = (sms: Exclude<ISmsMfaInformation, { $type: 'notEnabled' }>) => {
  if (sms.$type === 'unknown') return <div>Unknown</div>

  const added = formatAdded(sms.updatedAt)
  return (
    <>
      <div>Mobile number ({sms.phoneNumber ?? 'Unknown'})</div>
      {added && <div>{added}</div>}
    </>
  )
}

export const UserAuthenticationDetails = ({
  currentUser,
  actions,
}: UserAuthenticationDetailsProps) => {
  if (!currentUser)
    return (
      <ErrorState data-testid="failed-user-retrieval">
        {errorMessages.failedToRetrieveCurrentUser}
      </ErrorState>
    )

  return (
    <div>
      <h2>Sign in method</h2>
      <SummaryList>
        <SummaryListRow label="Password" value="*************">
          {actions?.changePassword !== undefined && (
            <SummaryListAction href={actions?.changePassword} visuallyHiddenText="password">
              Change
            </SummaryListAction>
          )}
        </SummaryListRow>
        {currentUser.mfaInformation.authApp.$type !== 'notEnabled' && (
          <SummaryListRow
            label="Authentication device"
            value={formatAuthAppMfaMethod(currentUser.mfaInformation.authApp)}
          >
            {actions?.changeMfa?.primary !== undefined && (
              <SummaryListAction
                href={actions.changeMfa.primary}
                visuallyHiddenText="update-primary-method"
              >
                Change
              </SummaryListAction>
            )}
          </SummaryListRow>
        )}
        {currentUser.mfaInformation.sms.$type !== 'notEnabled' && (
          <SummaryListRow
            label="Sms authenticator"
            value={formatSmsMfaMethod(currentUser.mfaInformation.sms)}
          >
            {actions?.changeMfa?.secondary !== undefined && (
              <SummaryListAction
                href={actions.changeMfa.secondary}
                visuallyHiddenText="update-backup-method"
              >
                Change
              </SummaryListAction>
            )}
          </SummaryListRow>
        )}
      </SummaryList>
      {(currentUser.mfaInformation.sms.$type !== 'set' ||
        currentUser.mfaInformation.authApp.$type !== 'set') &&
        actions?.addBackupMfa && (
          <Button elementType={Link} href={actions.addBackupMfa} variant="primary">
            Add another authentication method
          </Button>
        )}
    </div>
  )
}
