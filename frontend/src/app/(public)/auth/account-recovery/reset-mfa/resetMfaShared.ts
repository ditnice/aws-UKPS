import { formOptions, revalidateLogic } from '@tanstack/react-form'
import { createServerValidate } from '@tanstack/react-form-nextjs'
import z from 'zod'

import { CompleteMfaResetCommand } from '@/client/generated'
import { errorMessages } from '@/lib/form/errorMessages'

export const formSchema = z.object({
  token: z.string(),
  password: z.string().regex(/\S/, errorMessages.passwordRequired),
})

export const resetMfaFormOptions = formOptions({
  defaultValues: {
    token: '',
    password: '',
  } satisfies CompleteMfaResetCommand,
  validationLogic: revalidateLogic({
    mode: 'submit',
    modeAfterSubmission: 'submit',
  }),
  validators: {
    onDynamic: formSchema,
  },
})

export const serverValidate = createServerValidate({
  ...resetMfaFormOptions,
  onServerValidate: formSchema,
})
