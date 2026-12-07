'use client'

import { revalidateLogic, useForm } from '@tanstack/react-form'
import Link from 'next/link'
import { QRCodeSVG } from 'qrcode.react'
import { ChangeEvent, useState } from 'react'
import z from 'zod'

import {
  respondToMultiFactorAuthenticationSetupChallenge,
  verifyMultiFactorAuthentication,
  verifyMultiFactorAuthenticationUpdate,
} from '@/client/generated'
import { Button } from '@/components/Button/Button'
import { Input } from '@/components/Input/Input'
import { buildSignInHref } from '@/lib/auth/routing'
import { errorMessages } from '@/lib/form/errorMessages'
import { submitForm } from '@/lib/form/formErrorHandling'
import { getFieldErrorMessage } from '@/lib/form/getFieldErrorMessage'

import styles from './SetupMfaForm.module.scss'

function normaliseSecurityCode(value: string) {
  return value.replace(/[\s-]/g, '')
}

const signUpSetMfaSchema = z.object({
  securityCode: z
    .string()
    .trim()
    .min(1, errorMessages.securityCodeRequired)
    .refine(
      (value) => /^\d{6}$/.test(normaliseSecurityCode(value)),
      errorMessages.securityCodeFormat,
    ),
})

export const signUpMfaSetupSchema = z.object({
  authenticationSession: z.string().min(1),
  otpAuthUri: z.string().min(1),
  setupToken: z.string().min(1),
})

type CommonMfaSetupParameters = {
  otpAuthUri: string
}
type MfaSetupParameters = (
  | { type: 'update' }
  | { type: 'initialise'; setupToken: string; authenticationSession: string }
  | { type: 'signIn'; username: string; authenticationSession: string; returnTo?: string }
) &
  CommonMfaSetupParameters

type SignUpSetMfaFormValues = z.input<typeof signUpSetMfaSchema>
export type SignUpMfaSetup = z.infer<typeof signUpMfaSetupSchema>
type Setup2FAFormProps = {
  setup: MfaSetupParameters
  alternativeHref?: string
  hideAlternativeOptions?: boolean
  onSuccess?: () => void
}
const SetupMfaForm = ({
  setup,
  alternativeHref = '/',
  hideAlternativeOptions,
  onSuccess,
}: Setup2FAFormProps) => {
  const [submitError, setSubmitError] = useState<string | null>(null)
  const [signInVerificationFailed, setSignInVerificationFailed] = useState(false)
  const sendRequest = async (securityCode: string) => {
    const normalisedSecurityToken = normaliseSecurityCode(securityCode)
    if (setup.type === 'signIn') {
      return await respondToMultiFactorAuthenticationSetupChallenge({
        body: {
          username: setup.username,
          authenticationSession: setup.authenticationSession,
          code: normalisedSecurityToken,
        },
        credentials: 'include',
      })
    }
    if (setup.type === 'initialise') {
      return await verifyMultiFactorAuthentication({
        body: {
          authenticationSession: setup.authenticationSession,
          code: normalisedSecurityToken,
          setupToken: setup.setupToken,
        },
        credentials: 'include',
      })
    }
    return await verifyMultiFactorAuthenticationUpdate({
      body: { code: normalisedSecurityToken },
      credentials: 'include',
    })
  }
  const form = useForm({
    defaultValues: {
      securityCode: '',
    } satisfies SignUpSetMfaFormValues,
    validationLogic: revalidateLogic({
      mode: 'submit',
      modeAfterSubmission: 'submit',
    }),
    validators: {
      onDynamic: signUpSetMfaSchema,
    },
    onSubmit: async ({ value, formApi }) => {
      const { securityCode } = signUpSetMfaSchema.parse(value)
      setSubmitError(null)
      setSignInVerificationFailed(false)

      try {
        const result = await sendRequest(securityCode)

        if (!result.error) {
          if (onSuccess) onSuccess()
          return
        }

        // The sign-in setup challenge returns the same 401 for a wrong code and an expired
        // session, so the user is offered both retrying and restarting sign-in.
        if (setup.type === 'signIn' && result.response?.status === 401) {
          setSignInVerificationFailed(true)
          return
        }

        if (setup.type !== 'signIn' && result.response?.status === 400) {
          formApi.setErrorMap({
            onSubmit: {
              fields: {
                securityCode: errorMessages.incorrectMfaCode,
              },
            },
          })
          return
        }

        setSubmitError(
          result.error.detail ?? 'We could not verify your authentication code. Try again later.',
        )
      } catch {
        setSubmitError('We could not verify your authentication code. Try again later.')
      }
    },
  })
  const manualSetupKey = new URL(setup.otpAuthUri).searchParams.get('secret') ?? ''
  return (
    <>
      <QRCodeSVG
        aria-label="QR code for authenticator setup"
        value={setup.otpAuthUri}
        size={192}
        level="M"
      />
      <p>If you cannot scan the QR code, enter this setup key in your chosen authenticator:</p>
      <p>
        <strong>{manualSetupKey}</strong>
      </p>
      <hr></hr>
      <form
        method="post"
        noValidate
        onSubmit={(event) => {
          event.preventDefault()
          event.stopPropagation()
          void submitForm(form)
        }}
      >
        <form.Field name="securityCode">
          {(field) => {
            const errorMessage = getFieldErrorMessage(field.state.meta.errors)

            return (
              <Input
                autoComplete="one-time-code"
                error={Boolean(errorMessage)}
                errorMessage={errorMessage}
                hint="Enter the 6-digit authentication code shown in your authenticator."
                inputMode="numeric"
                label="Enter your authentication code"
                name={field.name}
                onBlur={field.handleBlur}
                onChange={(event: ChangeEvent<HTMLInputElement>) =>
                  field.handleChange(event.target.value)
                }
                type="text"
                value={field.state.value}
                width="one-quarter"
              />
            )
          }}
        </form.Field>

        {hideAlternativeOptions ? (
          <></>
        ) : (
          <Link href={alternativeHref}>I want to use a different way to sign in</Link>
        )}

        {submitError ? <p>{submitError}</p> : null}
        {/* TODO: [UKPS-870] Confirm the wording and placement of this message with design. */}
        {setup.type === 'signIn' && signInVerificationFailed ? (
          <p>
            We couldn&apos;t verify your code. Try again or{' '}
            <Link href={buildSignInHref(setup.returnTo)}>sign in again</Link>.
          </p>
        ) : null}

        <div className={styles.actions}>
          <Button type="submit" variant="cta">
            Continue
          </Button>
        </div>
      </form>
    </>
  )
}

export default SetupMfaForm
