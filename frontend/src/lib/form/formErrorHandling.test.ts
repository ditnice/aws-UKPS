import { AnyFieldLikeMetaBase, FieldApi, FormApi, revalidateLogic } from '@tanstack/react-form'
import { describe, expect, it, vi } from 'vitest'
import z from 'zod'

import {
  clearFormApiErrors,
  getFormStateServerErrors,
  submitForm,
  updateFormApiErrors,
} from './formErrorHandling'

const applyUpdater = (meta: Partial<AnyFieldLikeMetaBase>) => {
  const updater = clearFormApiErrors()
  if (typeof updater !== 'function') {
    throw new Error('Expected clearFormApiErrors to return an updater function')
  }
  return updater(meta as AnyFieldLikeMetaBase)
}

describe('clearFormApiErrors', () => {
  it('clears the submit error', () => {
    expect(applyUpdater({ errorMap: { onSubmit: 'API error' } }).errorMap.onSubmit).toBeUndefined()
  })

  it('keeps errors from other validators', () => {
    expect(
      applyUpdater({ errorMap: { onSubmit: 'API error', onDynamic: 'Enter a value' } }).errorMap,
    ).toEqual({ onSubmit: undefined, onDynamic: 'Enter a value' })
  })

  it('keeps the rest of the field meta', () => {
    expect(
      applyUpdater({ errorMap: { onSubmit: 'API error' }, isTouched: true, isBlurred: true }),
    ).toMatchObject({ isTouched: true, isBlurred: true })
  })
})

describe('getFormStateServerErrors', () => {
  const errors = {
    ConfirmationCode: ['The confirmation code is incorrect'],
    Email: ['Enter a valid email address'],
  }

  it('puts each error on its field, keyed in lower camel case', () => {
    expect(getFormStateServerErrors(errors, []).errorMap.onServer.fields).toEqual({
      confirmationCode: ['The confirmation code is incorrect'],
      email: ['Enter a valid email address'],
    })
  })

  it('returns every error as a form-level error when no field names are given', () => {
    expect(getFormStateServerErrors(errors, []).errors).toEqual([
      'The confirmation code is incorrect',
      'Enter a valid email address',
    ])
  })

  it('leaves the errors of the named fields out of the form-level errors', () => {
    expect(getFormStateServerErrors(errors, ['confirmationCode']).errors).toEqual([
      'Enter a valid email address',
    ])
  })
})

describe('submitForm', () => {
  type Values = { name: string }

  /**
   * A real TanStack form, set up as the app's forms are: validated by a schema, on submit only.
   * Using the library itself, not a fake, means an upgrade that changes how a submission treats
   * earlier errors makes these tests fail.
   */
  const setup = () => {
    const onSubmit = vi.fn()
    const form = new FormApi({
      defaultValues: { name: '' } satisfies Values,
      validationLogic: revalidateLogic({ mode: 'submit', modeAfterSubmission: 'submit' }),
      validators: { onDynamic: z.object({ name: z.string().min(1, 'Enter a name') }) },
      onSubmitMeta: {} as { returnToTaskList?: boolean },
      onSubmit,
    })
    form.mount()
    const field = new FieldApi({ form, name: 'name' })
    field.mount()
    return { form, field, onSubmit }
  }

  it('does not submit an invalid form, and shows its error', async () => {
    const { form, field, onSubmit } = setup()

    await submitForm(form)

    expect(onSubmit).not.toHaveBeenCalled()
    expect(field.state.meta.errors).toEqual([expect.objectContaining({ message: 'Enter a name' })])
  })

  it('submits a value corrected after a failed submit', async () => {
    const { form, field, onSubmit } = setup()

    await submitForm(form)
    field.handleChange('Hepatitis C')
    // The error stays until the next submit.
    expect(field.state.meta.errors).toHaveLength(1)

    await submitForm(form)

    expect(onSubmit).toHaveBeenCalledOnce()
    expect(field.state.meta.errors).toEqual([])
  })

  it('submits again after the server rejected an unchanged field', async () => {
    const { form, field, onSubmit } = setup()
    field.handleChange('x')
    form.setFieldMeta('name', updateFormApiErrors({ errors: { name: ['Server says no'] } }, 'name'))

    await submitForm(form)

    expect(onSubmit).toHaveBeenCalledOnce()
  })

  it('submits again after an error was set on the whole form', async () => {
    const { form, field, onSubmit } = setup()
    field.handleChange('x')
    form.setErrorMap({ onSubmit: { form: 'PendingEmailRequiredVerification', fields: {} } })

    await submitForm(form)

    expect(onSubmit).toHaveBeenCalledOnce()
    expect(form.state.errorMap.onSubmit).toBeUndefined()
  })

  it('passes the submit meta on', async () => {
    const { form, field, onSubmit } = setup()
    field.handleChange('x')

    await submitForm(form, { returnToTaskList: true })

    expect(onSubmit).toHaveBeenCalledWith(
      expect.objectContaining({ meta: { returnToTaskList: true } }),
    )
  })

  // Why submitForm exists. If this starts failing after a TanStack Form upgrade, the library now
  // handles resubmission itself, and submitForm may no longer be needed.
  it('is needed because the form alone will not submit a corrected value', async () => {
    const { form, field, onSubmit } = setup()

    await form.handleSubmit()
    field.handleChange('Hepatitis C')
    await form.handleSubmit()

    expect(onSubmit).not.toHaveBeenCalled()
  })
})
