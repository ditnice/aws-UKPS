import { formOptions, revalidateLogic } from '@tanstack/react-form'
import { createServerValidate } from '@tanstack/react-form-nextjs'
import z from 'zod'

import { ConfirmNewPasswordCommand } from '@/client/generated'
import { errorMessages } from '@/lib/form/errorMessages'

export const formSchema = z.object({
  email: z.email(),
  confirmationCode: z
    .string()
    .min(1, errorMessages.confirmationCodeRequired)
    .length(6, 'Confirmation code must be 6 characters long'),
  newPassword: z
    .string()
    .min(1, errorMessages.resetPasswordRequired)
    .min(8, errorMessages.passwordFormat)
    .max(256),
})

export const confirmPasswordResetFormOptions = formOptions({
  defaultValues: {
    email: '',
    confirmationCode: '',
    newPassword: '',
  } satisfies ConfirmNewPasswordCommand,
  validationLogic: revalidateLogic({
    mode: 'submit',
    modeAfterSubmission: 'submit',
  }),
  validators: {
    onDynamic: formSchema,
  },
})

export const serverValidate = createServerValidate({
  ...confirmPasswordResetFormOptions,
  onServerValidate: formSchema,
})
