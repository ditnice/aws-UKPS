import { GetSecretValueCommand, SecretsManagerClient } from '@aws-sdk/client-secrets-manager'

// RDS rotates a managed master password every 7 days and the old one stops working at once.
// pg asks for the password each time it opens a connection, and new connections use the cached
// password until it is this old, so this bounds how long they can fail after a rotation.
// Connections already open are not affected.
export const passwordRefreshMs = 60_000

type SecretsClient = Pick<SecretsManagerClient, 'send'>

export function regionFromSecretArn(secretArn: string): string {
  const region = secretArn.split(':')[3]
  if (!region) throw new Error('The database password secret ARN has no region.')
  return region
}

export function parsePassword(secretString: string | undefined): string {
  let parsed: unknown
  try {
    parsed = secretString ? JSON.parse(secretString) : undefined
  } catch {
    parsed = undefined
  }

  const password =
    parsed && typeof parsed === 'object' ? (parsed as Record<string, unknown>).password : undefined
  if (typeof password === 'string' && password.length > 0) return password

  // The message never includes the secret's content.
  throw new Error('The database password secret does not contain a "password" string.')
}

/**
 * Returns a pg password callback that reads the secret, caches it for passwordRefreshMs, and
 * shares one request between connections opened at the same time. If a refresh fails, the last
 * password read is used, as it may still be current.
 */
export function createSecretsManagerPasswordProvider(
  secretArn: string,
  client: SecretsClient = new SecretsManagerClient({ region: regionFromSecretArn(secretArn) }),
  now: () => number = Date.now,
): () => Promise<string> {
  let cached: { password: string; readAt: number } | undefined
  let pending: Promise<string> | undefined

  const read = async () => {
    const response = await client.send(new GetSecretValueCommand({ SecretId: secretArn }))
    const password = parsePassword(response.SecretString)
    cached = { password, readAt: now() }
    return password
  }

  return async () => {
    if (cached && now() - cached.readAt < passwordRefreshMs) return cached.password

    pending ??= read().finally(() => {
      pending = undefined
    })

    try {
      return await pending
    } catch (error) {
      if (cached) return cached.password
      throw error
    }
  }
}
