import Link from 'next/link'

import { buildAddBackupMfaLink } from '@/app/portal/user/me/add-mfa/navigate'
import { CurrentUserInformationDto } from '@/client/generated'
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
    sendRecoveryLink?: {
      primary?: string
      secondary?: string
    }
    changeMfa?: {
      primary?: string
      secondary?: string
    }
  }
}

const formatMfaMethod = (method: string, phoneNumber: string): string => {
  if (method === 'Sms') {
    return phoneNumber ? `Text message (${phoneNumber})` : 'Text message'
  }
  if (method === 'AuthenticatorApp') return 'Authenticator app'
  return method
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

  const mfaValue = formatMfaMethod(currentUser.mfaMethod, currentUser.mfaPhoneNumber)
  const backupMfaValue = currentUser.backupMfaMethod
    ? formatMfaMethod(currentUser.backupMfaMethod, currentUser.mfaPhoneNumber)
    : undefined
  const addBackupMfaHref = buildAddBackupMfaLink(currentUser.mfaMethod)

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
        <SummaryListRow label="Primary authentication method" value={mfaValue}>
          {actions?.sendRecoveryLink?.primary !== undefined && (
            <SummaryListAction
              href={actions.sendRecoveryLink.primary}
              visuallyHiddenText="primary-recovery-link"
            >
              Send recovery link
            </SummaryListAction>
          )}
          {actions?.changeMfa?.primary !== undefined && (
            <SummaryListAction
              href={actions.changeMfa.primary}
              visuallyHiddenText="update-primary-method"
            >
              Change
            </SummaryListAction>
          )}
        </SummaryListRow>
        {backupMfaValue !== undefined && (
          <SummaryListRow label="Backup authentication method" value={backupMfaValue}>
            {actions?.sendRecoveryLink?.secondary !== undefined && (
              <SummaryListAction
                href={actions.sendRecoveryLink.secondary}
                visuallyHiddenText="backup-recovery-link"
              >
                Send recovery link
              </SummaryListAction>
            )}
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
      {!backupMfaValue && addBackupMfaHref && (
        <Button elementType={Link} href={addBackupMfaHref} variant="primary">
          Add another authentication method
        </Button>
      )}
    </div>
  )
}
