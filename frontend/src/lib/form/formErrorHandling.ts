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
export const getFormStateServerErrors = (errors: Errors, fieldNames: string[] = []) => {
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
