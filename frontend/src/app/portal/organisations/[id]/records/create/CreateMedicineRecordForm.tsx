'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
import { useRouter } from 'next/navigation'
import { ChangeEvent, useMemo, useState } from 'react'
import z from 'zod'

import { createRecord, CreateRecordCommand } from '@/client/generated'
import { AddAnother } from '@/components/AddAnother/AddAnother'
import { Autocomplete } from '@/components/Autocomplete/Autocomplete'
import { Button } from '@/components/Button/Button'
import { Input } from '@/components/Input/Input'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { SessionProblemMessage } from '@/components/SessionProblemMessage/SessionProblemMessage'
import { Textarea } from '@/components/Textarea/Textarea'
import { getCompanyCodeSuggestions } from '@/lib/form/companyCodeSuggestions'
import { errorMessages, maxRecordTextLength } from '@/lib/form/errorMessages'
import { updateFormApiErrors } from '@/lib/form/formErrorHandling'
import { getFieldErrorMessage } from '@/lib/form/getFieldErrorMessage'
import { trackSaveSession, type SessionProblem } from '@/lib/form/sessionSaveOutcome'
import { isValidationProblemDetails } from '@/lib/responses/typeGuards'

import styles from './CreateMedicineRecordForm.module.scss'

const inputWidth = 'two-thirds'

const isDistinctIgnoringCase = (values: string[]) =>
  new Set(values.map((value) => value.toLowerCase())).size === values.length

export const createRecordCommandSchema = z.object({
  organisationId: z.number(),
  companyCode: z
    .string()
    .trim()
    .min(1, errorMessages.companyCodeRequired)
    .max(maxRecordTextLength, errorMessages.companyCodeTooLong),
  // Other identifiers are optional, so blank entries are dropped rather than rejected.
  otherIdentifiers: z
    .array(z.string().trim().max(maxRecordTextLength, errorMessages.otherIdentifierTooLong))
    .transform((values) => values.filter(Boolean)),
  brandedName: z
    .string()
    .trim()
    .max(maxRecordTextLength, errorMessages.brandedNameTooLong)
    .nullish()
    .transform((value) => value || null),
  genericNames: z
    .array(
      z
        .string()
        .trim()
        .min(1, errorMessages.genericNameRequired)
        .max(maxRecordTextLength, errorMessages.genericNameTooLong),
    )
    .min(1, errorMessages.genericNameRequired)
    .refine(isDistinctIgnoringCase, errorMessages.genericNamesDistinct),
  recordTitle: z
    .string()
    .trim()
    .min(1, errorMessages.recordTitleRequired)
    .max(100, errorMessages.recordTitleTooLong),
})

type CreateMedicineRecordFormProps = {
  organisationId: number
}
type CreateError =
  | { kind: 'failed' }
  // The request may have reached the API, so a record may already exist.
  | { kind: 'outcomeUnknown' }
  | { kind: 'session'; problem: SessionProblem }

const CreateMedicineRecordForm = ({ organisationId }: CreateMedicineRecordFormProps) => {
  const router = useRouter()
  const recordsHref = `/portal/organisations/${organisationId}/records`
  const [error, setError] = useState<CreateError | null>(null)
  const [isSubmitting, setIsSubmitting] = useState(false)
  const getSuggestions = useMemo(() => getCompanyCodeSuggestions(organisationId), [organisationId])
  const defaultValues: CreateRecordCommand = {
    organisationId,
    companyCode: '',
    otherIdentifiers: [''],
    brandedName: '',
    genericNames: [''],
    recordTitle: '',
  }
  const form = useForm({
    defaultValues,
    onSubmit: async ({ value, formApi }) => {
      setError(null)
      setIsSubmitting(true)
      const data = createRecordCommandSchema.parse(value)
      // Never navigates on a session problem, so the answers stay on the page to save again.
      const session = trackSaveSession()
      const {
        data: created,
        error,
        response,
      } = await createRecord({ body: data, fetch: session.fetch })

      const sessionProblem = session.problem()
      if (sessionProblem) {
        // A 401 is rejected before the record is created, so saving again is safe.
        setIsSubmitting(false)
        setError({ kind: 'session', problem: sessionProblem })
        return
      }

      if (response?.ok) {
        // Go to the record's task list, when its type has a content form the user can edit.
        router.push(
          created?.canEditContent
            ? `/portal/records/${created.recordId}/task-list?action=draft-saved`
            : recordsHref,
        )
        return
      }

      setIsSubmitting(false)
      // No response, or a gateway error, does not show that the record was not created. It is not
      // retried automatically, and the user is asked to check before saving again.
      setError(
        !response || response.status >= 500 ? { kind: 'outcomeUnknown' } : { kind: 'failed' },
      )

      if (isValidationProblemDetails(error)) {
        formApi.setFieldMeta('companyCode', updateFormApiErrors(error, 'CompanyCode'))
        formApi.setFieldMeta('brandedName', updateFormApiErrors(error, 'BrandedName'))
        formApi.setFieldMeta('genericNames', updateFormApiErrors(error, 'GenericNames'))
        formApi.setFieldMeta('otherIdentifiers', updateFormApiErrors(error, 'OtherIdentifiers'))
        formApi.setFieldMeta('recordTitle', updateFormApiErrors(error, 'RecordTitle'))
      }
    },
    validationLogic: revalidateLogic({
      mode: 'submit',
      modeAfterSubmission: 'blur',
    }),
    validators: {
      onDynamic: createRecordCommandSchema,
    },
  })
  return (
    <form
      method="post"
      noValidate
      onSubmit={(event) => {
        event.preventDefault()
        event.stopPropagation()
        void form.handleSubmit()
      }}
    >
      {error?.kind === 'session' && <SessionProblemMessage problem={error.problem} />}
      {error?.kind === 'failed' && <ErrorState>{errorMessages.creatingNewRecordError}</ErrorState>}
      {error?.kind === 'outcomeUnknown' && (
        <ErrorState>
          <p>{errorMessages.creatingNewRecordOutcomeUnknown}</p>
          <p>
            <a href={recordsHref} target="_blank" rel="noopener noreferrer">
              Check your records (opens in a new tab)
            </a>{' '}
            before saving again, so you do not create the record twice. Your answers are still here.
          </p>
        </ErrorState>
      )}
      <div className={styles.question}>
        <form.Field
          name="companyCode"
          validators={{ onDynamic: createRecordCommandSchema.shape.companyCode }}
        >
          {(field) => {
            const errorMessage = getFieldErrorMessage(field.state.meta.errors)
            return (
              <Autocomplete
                error={Boolean(errorMessage)}
                errorMessage={errorMessage}
                getSuggestions={getSuggestions}
                label="Company code"
                hint="Enter the primary internal code or working name your company uses for this product seeking market access."
                name={field.name}
                onBlur={field.handleBlur}
                onChange={field.handleChange}
                value={field.state.value}
                width={inputWidth}
              />
            )
          }}
        </form.Field>
      </div>
      <div className={styles.question}>
        <form.Field name="otherIdentifiers" mode="array">
          {(field) => (
            <AddAnother
              legend="Other names and identifiers (optional)"
              labelPrefix="Other names and identifiers (optional)"
              itemLabel="Identifier"
              hint="Enter any other development names, synonyms, or identifiers that you want to associate with this product."
              addItemLabel="Add another identifier"
              removeItemLabel="Remove"
              field={field}
              getSubfield={(name, renderInputs) => (
                <form.Field name={name}>{renderInputs}</form.Field>
              )}
            />
          )}
        </form.Field>
      </div>
      <div className={styles.question}>
        <form.Field name="brandedName">
          {(field) => {
            const errorMessage = getFieldErrorMessage(field.state.meta.errors)
            return (
              <Input
                error={Boolean(errorMessage)}
                errorMessage={errorMessage}
                label="Branded name (optional)"
                hint="Enter the name this medicine is sold under. For example, Humira, Lipitor."
                name={field.name}
                onBlur={field.handleBlur}
                onChange={(event: ChangeEvent<HTMLInputElement>) =>
                  field.handleChange(event.target.value)
                }
                value={field.state.value ?? ''}
                width={inputWidth}
              />
            )
          }}
        </form.Field>
      </div>
      <div className={styles.question}>
        <form.Field name="genericNames" mode="array">
          {(field) => (
            <AddAnother
              legend="Active substance"
              labelPrefix="Active substance"
              itemLabel="Generic name"
              hint="Enter the standard, non-proprietary name for the active substances. For example, adalimumab, atorvastatin."
              addItemLabel="Add another active substance"
              removeItemLabel="Remove"
              field={field}
              getSubfield={(name, renderInputs) => (
                <form.Field
                  name={name}
                  validators={{ onDynamic: createRecordCommandSchema.shape.genericNames.element }}
                >
                  {renderInputs}
                </form.Field>
              )}
            />
          )}
        </form.Field>
      </div>
      <div className={styles.question}>
        <form.Field name="recordTitle">
          {(field) => {
            const errorMessage = getFieldErrorMessage(field.state.meta.errors)
            return (
              <Textarea
                error={Boolean(errorMessage)}
                errorMessage={errorMessage}
                label="Record title"
                name={field.name}
                hint="Enter a title to help you to identify this record. This information is not shown to horizon scanning users. You can enter up to 100 characters."
                onBlur={field.handleBlur}
                onChange={(event: ChangeEvent<HTMLTextAreaElement>) =>
                  field.handleChange(event.target.value)
                }
                value={field.state.value}
              />
            )
          }}
        </form.Field>
      </div>
      <div className={styles.actions}>
        <Button disabled={isSubmitting} type="submit" variant="cta">
          Save and continue
        </Button>
      </div>
    </form>
  )
}

export default CreateMedicineRecordForm
