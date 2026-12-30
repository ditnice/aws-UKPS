import { AnyFieldLikeMetaBase, AnyFormApi, Updater } from '@tanstack/react-form'

import { ValidationProblemDetails } from '@/client/generated'

export type Errors = { [key: string]: string[] }
export const lowerCamelCaseKeys = (errors: Errors): Errors => {
  return Object.fromEntries(
    Object.entries(errors).map(([key, value]) => [
      key.charAt(0).toLowerCase() + key.slice(1),
      value,
    ]),
  )
}

/**
 * Puts a validation problem's errors on the fields they are keyed to. Those keyed to one of
 * `fieldNames`, the fields that show their own errors, are left out of the form-level errors so
 * they are not shown twice.
 */
export const getFormStateServerErrors = (errors: Errors, fieldNames: string[]) => {
  const fields = lowerCamelCaseKeys(errors)
  return {
    errorMap: { onServer: { fields } },
    errors: Object.entries(fields)
      .filter(([key]) => !fieldNames.includes(key))
      .flatMap(([, messages]) => messages),
  }
}

export const updateFormApiErrors = (
  validationProblemDetails: ValidationProblemDetails,
  key: string,
): Updater<AnyFieldLikeMetaBase> => {
  return (meta) => ({
    ...meta,
    errorMap: {
      ...meta.errorMap,
      onSubmit: validationProblemDetails.errors[key],
    },
  })
}

export const clearFormApiErrors = (): Updater<AnyFieldLikeMetaBase> => {
  return (meta) => ({
    ...meta,
    errorMap: {
      ...meta.errorMap,
      onSubmit: undefined,
    },
  })
}

type ServerErrorState = { errorMap?: { onServer?: { fields?: Record<string, unknown> } } }

/**
 * The server's errors as each shown field's own `onServer` error, so each clears only when its own
 * field changes (see `clearServerFieldError`) rather than all clearing together.
 */
export const getServerFieldMeta = (state: unknown, fieldNames: readonly string[]) => {
  const fields = (state as ServerErrorState).errorMap?.onServer?.fields
  return Object.fromEntries(
    fieldNames.map((name) => [name, { errorMap: { onServer: fields?.[name] } }]),
  )
}

export const clearServerFieldError = (): Updater<AnyFieldLikeMetaBase> => {
  return (meta) => ({
    ...meta,
    errorMap: { ...meta.errorMap, onServer: undefined },
  })
}

/**
 * Clears the errors the server set on any field, before the form is submitted again. Only a change
 * to the field removes them otherwise, so resubmitting an unchanged field would be blocked.
 */
const clearAllFormApiErrors = (form: AnyFormApi) => {
  for (const name of Object.keys(form.state.fieldMeta)) {
    form.setFieldMeta(name, clearFormApiErrors())
  }
}

/**
 * Submits a form that validates on submit only. Before submitting, the form checks each field for
 * errors, but only re-runs its own validation afterwards, so errors left by the previous attempt
 * would stop a corrected form from submitting. This clears the server's errors, on the fields and
 * on the form, and re-runs the form's validation first.
 *
 * Use this, never `form.handleSubmit()` directly: a lint rule enforces it.
 *
 * The form's validators run twice on each submit, once here and once in `handleSubmit`. That is
 * cheap for the Zod schemas used today, but an async validator (`onDynamicAsync`) would also run
 * twice, network calls included, so it would need deduplicating first.
 *
 * This depends on how TanStack Form 1.33 orders its submit checks; the tests in
 * formErrorHandling.test.ts run against the real library and show when an upgrade changes that.
 */
export const submitForm = async <TForm extends AnyFormApi>(
  form: TForm,
  meta?: Parameters<TForm['handleSubmit']>[0],
) => {
  clearAllFormApiErrors(form)
  // An error set on the whole form, such as the email verification one, counts against its validity.
  form.setErrorMap({ onSubmit: undefined })
  await form.validate('submit')
  await form.handleSubmit(meta)
}
