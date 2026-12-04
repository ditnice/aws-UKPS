import Link from 'next/link'

import { CurrentUserInformationDto } from '@/client/generated'
import { Button } from '@/components/Button/Button'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import {
  SummaryList,
  SummaryListAction,
  SummaryListRow,
} from '@/components/SummaryList/SummaryList'
import { errorMessages } from '@/lib/form/errorMessages'

import { buildAddBackupMfaLink } from '../add-mfa/navigate'
import { buildUpdateUserMfaLink } from '../update-mfa/navigate'
import { buildUpdateUserSmsMfaLink } from '../update-sms-mfa/navigate'

const formatMfaMethod = (method: string, phoneNumber: string): string => {
  if (method === 'Sms') {
    return phoneNumber ? `Text message (${phoneNumber})` : 'Text message'
  }
  if (method === 'AuthenticatorApp') return 'Authenticator app'
  return method
}

export const UserAuthenticationDetails = ({
  currentUser,
}: {
  currentUser: CurrentUserInformationDto | undefined
}) => {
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
          <SummaryListAction href="#change-password" visuallyHiddenText="password">
            Change
          </SummaryListAction>
        </SummaryListRow>
        <SummaryListRow label="Primary authentication method" value={mfaValue}>
          <SummaryListAction href="#send-recovery-link" visuallyHiddenText="primary-recovery-link">
            Send recovery link
          </SummaryListAction>
          <SummaryListAction
            href={buildUpdateUserMfaLink()}
            visuallyHiddenText="update-primary-method"
          >
            Change
          </SummaryListAction>
        </SummaryListRow>
        {backupMfaValue !== undefined && (
          <SummaryListRow label="Backup authentication method" value={backupMfaValue}>
            <SummaryListAction href="#make-primary-method" visuallyHiddenText="make-primary">
              Make primary method
            </SummaryListAction>
            <SummaryListAction
              href="#send-backup-method-recovery-link"
              visuallyHiddenText="backup-recovery-link"
            >
              Send recovery link
            </SummaryListAction>
            {currentUser.backupMfaMethod === 'Sms' && (
              <SummaryListAction
                href={buildUpdateUserSmsMfaLink()}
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
