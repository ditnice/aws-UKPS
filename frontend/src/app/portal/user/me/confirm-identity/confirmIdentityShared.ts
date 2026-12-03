import { formOptions, revalidateLogic } from '@tanstack/react-form'
import { createServerValidate } from '@tanstack/react-form-nextjs'
import { z } from 'zod'

import { errorMessages } from '@/lib/form/errorMessages'

const validationLogic = revalidateLogic({ mode: 'submit', modeAfterSubmission: 'blur' })

export const passwordSchema = z.object({
  password: z.string().min(1, errorMessages.currentPasswordRequired),
})

export const passwordFormOptions = formOptions({
  defaultValues: { password: '' },
  validationLogic,
  validators: { onDynamic: passwordSchema },
})

export const serverValidatePassword = createServerValidate({
  ...passwordFormOptions,
  onServerValidate: passwordSchema,
})

export const normaliseCode = (value: string) => value.replace(/[\s-]/g, '')

export const codeSchema = z.object({
  code: z
    .string()
    .trim()
    .min(1, errorMessages.securityCodeRequired)
    .refine((value) => /^\d{6}$/.test(normaliseCode(value)), errorMessages.securityCodeFormat),
})

export const codeFormOptions = formOptions({
  defaultValues: { code: '' },
  validationLogic,
  validators: { onDynamic: codeSchema },
})

export const serverValidateCode = createServerValidate({
  ...codeFormOptions,
  onServerValidate: codeSchema,
})

export const unexpectedErrorMessage =
  'We could not confirm your identity. Please try again, and contact support if the problem continues.'
export const tooManyRequestsMessage =
  'Too many attempts have been made. Please wait a few minutes, then try again.'
export const noMfaMethodMessage =
  'You need a two-factor authentication method to make this change. Contact support for help.'
