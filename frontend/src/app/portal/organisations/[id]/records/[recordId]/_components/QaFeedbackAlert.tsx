import { Alert } from '@/components/Alert/Alert'
import PlainTextContent from '@/components/PlainText/PlainTextContent'

const alertContent = {
  required: {
    heading: 'Changes to record required',
    intro: 'This record has been reviewed by QA and the following revisions are required:',
  },
  requested: {
    heading: 'Changes to record requested',
    intro:
      'This record has been reviewed by QA and the following changes have been requested but are not mandatory:',
  },
} satisfies Record<string, { heading: string; intro: string }>

export type QaFeedbackAlertVariant = keyof typeof alertContent

export type QaFeedbackAlertProps = {
  variant: QaFeedbackAlertVariant
  note: string
}

export const QaFeedbackAlert = ({ variant, note }: QaFeedbackAlertProps) => {
  const { heading, intro } = alertContent[variant]
  return (
    <Alert type="success">
      <h3>{heading}</h3>
      <p>{intro}</p>
      <PlainTextContent text={note} />
    </Alert>
  )
}
