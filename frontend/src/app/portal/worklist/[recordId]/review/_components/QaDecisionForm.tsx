'use client'

import { useRouter } from 'next/navigation'
import { useState } from 'react'

import type { QaDecision } from '@/client/generated'
import { Button } from '@/components/Button/Button'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { Radio, Radios } from '@/components/Radios/Radios'
import { Textarea } from '@/components/Textarea/Textarea'
import { maxRecordTextareaLength } from '@/lib/form/errorMessages'

import {
  buildQaReviewHref,
  missingDecisionError,
  qaDecisionOrder,
  qaDecisions,
} from '../_lib/qaDecisions'
import { saveQaDecision, useSavedQaDecision } from '../_lib/qaDecisionStorage'

import type { ChangeEvent, SubmitEvent } from 'react'

type QaDecisionFormProps = {
  recordId: number
}

/**
 * Asks for QA's decision on the record and saves it for the confirmation page. The two decisions
 * that request changes reveal a text box for the details. A decision saved earlier, such as when
 * the user comes back from the confirmation page, is shown again.
 */
export const QaDecisionForm = ({ recordId }: QaDecisionFormProps) => {
  const { isClient, saved } = useSavedQaDecision(recordId)

  // Remounted once the saved decision can be read, so it becomes the form's starting values.
  return (
    <DecisionForm
      key={isClient ? 'client' : 'server'}
      recordId={recordId}
      initialDecision={saved?.decision}
      initialDetails={saved?.details ?? ''}
    />
  )
}

type DecisionFormProps = QaDecisionFormProps & {
  initialDecision: QaDecision | undefined
  initialDetails: string
}

const DecisionForm = ({ recordId, initialDecision, initialDetails }: DecisionFormProps) => {
  const router = useRouter()
  const [selected, setSelected] = useState<QaDecision | undefined>(initialDecision)
  const [radioError, setRadioError] = useState(false)
  const [details, setDetails] = useState(initialDetails)
  const [detailsError, setDetailsError] = useState(false)
  const [saveFailed, setSaveFailed] = useState(false)

  const handleSubmit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (!selected) {
      setRadioError(true)
      return
    }

    const asksForDetails = qaDecisions[selected].detailsLabel !== undefined
    const trimmedDetails = details.trim()
    if (asksForDetails && trimmedDetails === '') {
      setDetailsError(true)
      return
    }

    const answers = { decision: selected, details: asksForDetails ? trimmedDetails : undefined }
    if (!saveQaDecision(recordId, answers)) {
      setSaveFailed(true)
      return
    }

    router.push(buildQaReviewHref(recordId, selected))
  }

  return (
    <form method="post" onSubmit={handleSubmit}>
      {saveFailed && (
        <ErrorState>There was a problem saving your decision. Please try again later.</ErrorState>
      )}

      <Radios
        headingLevel={2}
        legend="Quality assurance decision"
        name="decision"
        error={radioError ? missingDecisionError : undefined}
        value={selected ?? null}
        onChange={(value) => {
          const decision = qaDecisionOrder.find((decision) => decision === value)
          if (decision) {
            setSelected(decision)
            setRadioError(false)
          }
        }}
      >
        {qaDecisionOrder.map((decision) => {
          const { label, detailsLabel, detailsError: detailsErrorMessage } = qaDecisions[decision]
          return (
            <Radio
              key={decision}
              label={label}
              value={decision}
              conditional={
                detailsLabel ? (
                  <Textarea
                    label={detailsLabel}
                    name={`${decision}-details`}
                    value={details}
                    maxLength={maxRecordTextareaLength}
                    onChange={(event: ChangeEvent<HTMLTextAreaElement>) => {
                      setDetails(event.target.value)
                      setDetailsError(false)
                    }}
                    error={detailsError}
                    errorMessage={detailsErrorMessage}
                  />
                ) : undefined
              }
            />
          )
        })}
      </Radios>

      <Button type="submit" variant="cta">
        Continue
      </Button>
    </form>
  )
}
