import type { MfaInformationDto } from '@/client/generated/types.gen'
import { getMfaMethodUsed } from '@/lib/auth/mfaMethodUsedCookie'
import { hasNoPrimaryMfaFlag } from '@/lib/auth/noPrimaryMfaFlagCookie'

import { RecordActionAlert } from '../organisations/[id]/records/_components/RecordActionAlert'
import { SetUpPrimaryMfaAlert } from '../organisations/[id]/records/_components/SetUpPrimaryMfaAlert'
import { SmsUsedToLogInAlert } from '../organisations/[id]/records/_components/SmsUsedToLogInAlert'

import type { RecordAlertAction } from '../organisations/[id]/records/_lib/recordActionAlert'

export type LandingPageAlertsProps = {
  recordAction?: RecordAlertAction
  mfaInformation?: MfaInformationDto
}

export async function LandingPageAlerts({ recordAction, mfaInformation }: LandingPageAlertsProps) {
  const hasSmsOnly =
    mfaInformation?.sms.$type === 'set' && mfaInformation?.authApp.$type === 'notEnabled'
  const setUpPrimaryMfa = hasSmsOnly && (await hasNoPrimaryMfaFlag())
  const signedInWithSms =
    mfaInformation?.authApp.$type === 'set' && (await getMfaMethodUsed()) === 'Sms'

  return (
    <>
      {recordAction && <RecordActionAlert action={recordAction} />}
      {setUpPrimaryMfa && <SetUpPrimaryMfaAlert />}
      {signedInWithSms && <SmsUsedToLogInAlert />}
    </>
  )
}
