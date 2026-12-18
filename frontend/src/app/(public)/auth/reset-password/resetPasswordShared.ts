import { formOptions, revalidateLogic } from '@tanstack/react-form'
import { createServerValidate } from '@tanstack/react-form-nextjs'
import z from 'zod'

import { InitiateForgottenPasswordProcedureCommand } from '@/client/generated'
import { errorMessages } from '@/lib/form/errorMessages'

export const resetEmailCookieName = 'reset-email'

export const formSchema = z.object({
  email: z
    .string()
    .min(1, errorMessages.personalEmailRequired)
    .pipe(z.email(errorMessages.emailFormat)),
})

export const passwordRestFormOptions = formOptions({
  defaultValues: {
    email: '',
  } satisfies InitiateForgottenPasswordProcedureCommand,
  validationLogic: revalidateLogic({
    mode: 'submit',
    modeAfterSubmission: 'submit',
  }),
  validators: {
    onDynamic: formSchema,
  },
})

export const serverValidate = createServerValidate({
  ...passwordRestFormOptions,
  onServerValidate: formSchema,
})
