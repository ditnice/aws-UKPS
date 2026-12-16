import { Alert } from '@/components/Alert/Alert'

import type { QaDecidedAction } from '../[recordId]/review/_lib/qaDecisions'

export type QaDecisionAlertProps = {
  action: QaDecidedAction
}

export const QaDecisionAlert = ({ action }: QaDecisionAlertProps) => {
  switch (action) {
    case 'approved':
      return (
        <Alert type="success" showOnce="action">
          <h3>Record approved</h3>
          <p>
            This information will now be shown to horizon scanning users. The company who own this
            record will be notified.
          </p>
        </Alert>
      )
    case 'approved-with-changes':
      return (
        <Alert type="success" showOnce="action">
          <h3>Record approved with requested changes</h3>
          <p>
            This information will not be shown to horizon scanning users. The organisation who own
            this record will be notified of the required changes.
          </p>
        </Alert>
      )
    case 'rejected':
      return (
        <Alert type="success" showOnce="action">
          <h3>Record rejected</h3>
          <p>
            This information will not be shown to horizon scanning users. The organisation who own
            this record will be notified of the required changes.
          </p>
        </Alert>
      )
  }
}
