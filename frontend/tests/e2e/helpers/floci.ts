import { z } from 'zod'

import { requireEnvironmentVariable } from './test-environment'

const userPoolId = 'eu-west-2_e2e'
const emailQueueUrl = 'http://floci:4566/000000000000/ukps-e2e-email'

const queueSchema = z.object({ messages: z.array(z.object({ Body: z.string() })) })
const queuedEmailSchema = z.object({
  RecipientAddress: z.string(),
  Email: z.object({ $type: z.string(), MfaResetLink: z.url().optional() }),
})
const smsSchema = z.object({ messages: z.array(z.object({ Message: z.string() })) })
const cognitoEmailSchema = z.object({
  messages: z.array(
    z.object({
      Destination: z.object({ ToAddresses: z.array(z.string()) }).optional(),
      Body: z
        .object({ text_part: z.string().nullable(), html_part: z.string().nullable() })
        .optional(),
    }),
  ),
})

const flociFetch = async ({ path, init }: { path: string; init?: RequestInit }) => {
  const response = await fetch(new URL(path, requireEnvironmentVariable('E2E_FLOCI_URL')), init)
  if (!response.ok) {
    throw new Error(`Floci ${path} failed: ${response.status} ${await response.text()}`)
  }
  return response
}

type CognitoCall = { action: string; parameters: Record<string, unknown> }

const callCognito = ({ action, parameters }: CognitoCall) =>
  flociFetch({
    path: '/',
    init: {
      method: 'POST',
      headers: {
        'content-type': 'application/x-amz-json-1.1',
        'x-amz-target': `AWSCognitoIdentityProviderService.${action}`,
      },
      body: JSON.stringify(parameters),
    },
  })

type CognitoAdminCall = { action: string; username: string; parameters?: Record<string, unknown> }

const callCognitoAdmin = ({ action, username, parameters }: CognitoAdminCall) =>
  callCognito({
    action,
    parameters: { UserPoolId: userPoolId, Username: username, ...parameters },
  })

/**
 * Throws if Cognito rejects the refresh token. Floci never returns a rotated token, so a successful
 * refresh through the backend fails with a 500.
 */
export const assertRefreshTokenAccepted = (refreshToken: string) =>
  callCognito({
    action: 'GetTokensFromRefreshToken',
    parameters: {
      ClientId: 'e2e',
      ClientSecret: 'e2e_client_secret_not_a_secret',
      RefreshToken: refreshToken,
    },
  })

type CognitoUser = { username: string; email: string; password: string }

export const createCognitoUser = async ({ username, email, password }: CognitoUser) => {
  await callCognitoAdmin({
    action: 'AdminCreateUser',
    username,
    parameters: {
      MessageAction: 'SUPPRESS',
      UserAttributes: [
        { Name: 'email', Value: email },
        { Name: 'email_verified', Value: 'true' },
      ],
    },
  })
  await callCognitoAdmin({
    action: 'AdminSetUserPassword',
    username,
    parameters: { Password: password, Permanent: true },
  })
}

type EnableSmsArgs = { username: string; phoneNumber: string; hasAuthenticator: boolean }

export const enableSmsMfa = async ({ username, phoneNumber, hasAuthenticator }: EnableSmsArgs) => {
  await callCognitoAdmin({
    action: 'AdminUpdateUserAttributes',
    username,
    parameters: {
      UserAttributes: [
        { Name: 'phone_number', Value: phoneNumber },
        { Name: 'phone_number_verified', Value: 'true' },
      ],
    },
  })
  // No preference, as the backend sets it, so Cognito lets the user choose between both methods.
  await callCognitoAdmin({
    action: 'AdminSetUserMFAPreference',
    username,
    parameters: {
      SMSMfaSettings: { Enabled: true, PreferredMfa: false },
      SoftwareTokenMfaSettings: { Enabled: hasAuthenticator, PreferredMfa: false },
    },
  })
}

/** Emails the backend has queued for a recipient, oldest first. Reading doesn't consume them. */
export const readQueuedEmails = async (recipient: string) => {
  const query = new URLSearchParams({ QueueUrl: emailQueueUrl })
  const response = await flociFetch({ path: `/_aws/sqs/messages?${query}` })
  const { messages } = queueSchema.parse(await response.json())
  return messages
    .map(({ Body }) => queuedEmailSchema.parse(JSON.parse(Body)))
    .filter(({ RecipientAddress }) => RecipientAddress === recipient)
    .map(({ Email }) => Email)
}

const findCode = (message: string | null | undefined) => /\b\d{6}\b/.exec(message ?? '')?.[0]

export const readSmsCode = async (phoneNumber: string) => {
  const query = new URLSearchParams({ phone: phoneNumber })
  const response = await flociFetch({ path: `/_aws/sns?${query}` })
  return findCode(smsSchema.parse(await response.json()).messages.at(-1)?.Message)
}

/** The code Cognito emails for a forgotten password. */
export const readPasswordResetCode = async (recipient: string) => {
  const response = await flociFetch({ path: '/_aws/ses' })
  const body = cognitoEmailSchema
    .parse(await response.json())
    .messages.filter(({ Destination }) => Destination?.ToAddresses.includes(recipient))
    .at(-1)?.Body
  return findCode(body?.text_part ?? body?.html_part)
}
