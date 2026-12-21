import { GetSecretValueCommand } from '@aws-sdk/client-secrets-manager'
import { describe, expect, it, vi } from 'vitest'

import {
  createSecretsManagerPasswordProvider,
  parsePassword,
  passwordRefreshMs,
  regionFromSecretArn,
} from './secretsManagerPassword'

const secretArn = 'arn:aws:secretsmanager:eu-west-2:123456789012:secret:rds!cluster-abc'

const secret = (password: string) => ({
  SecretString: JSON.stringify({ username: 'ukpsadmin', password }),
})

describe('createSecretsManagerPasswordProvider', () => {
  it('reads the password from the secret', async () => {
    const send = vi.fn().mockResolvedValue(secret('first'))
    const getPassword = createSecretsManagerPasswordProvider(secretArn, { send })

    await expect(getPassword()).resolves.toBe('first')
    const command = send.mock.calls[0]?.[0] as GetSecretValueCommand
    expect(command).toBeInstanceOf(GetSecretValueCommand)
    expect(command.input).toEqual({ SecretId: secretArn })
  })

  it('caches the password, then picks up a rotated one once the cache is stale', async () => {
    let time = 0
    const send = vi.fn().mockResolvedValueOnce(secret('first')).mockResolvedValue(secret('rotated'))
    const getPassword = createSecretsManagerPasswordProvider(secretArn, { send }, () => time)

    await expect(getPassword()).resolves.toBe('first')
    time = passwordRefreshMs - 1
    await expect(getPassword()).resolves.toBe('first')
    expect(send).toHaveBeenCalledTimes(1)

    time = passwordRefreshMs
    await expect(getPassword()).resolves.toBe('rotated')
    expect(send).toHaveBeenCalledTimes(2)
  })

  it('shares one request between connections opened at the same time', async () => {
    const send = vi.fn().mockResolvedValue(secret('first'))
    const getPassword = createSecretsManagerPasswordProvider(secretArn, { send })

    await expect(Promise.all([getPassword(), getPassword(), getPassword()])).resolves.toEqual([
      'first',
      'first',
      'first',
    ])
    expect(send).toHaveBeenCalledTimes(1)
  })

  it('keeps the last password when a refresh fails', async () => {
    let time = 0
    const send = vi
      .fn()
      .mockResolvedValueOnce(secret('first'))
      .mockRejectedValueOnce(new Error('throttled'))
      .mockResolvedValue(secret('rotated'))
    const getPassword = createSecretsManagerPasswordProvider(secretArn, { send }, () => time)

    await getPassword()
    time = passwordRefreshMs
    await expect(getPassword()).resolves.toBe('first')
    await expect(getPassword()).resolves.toBe('rotated')
  })

  it('fails when the first read fails', async () => {
    const send = vi.fn().mockRejectedValue(new Error('access denied'))
    const getPassword = createSecretsManagerPasswordProvider(secretArn, { send })

    await expect(getPassword()).rejects.toThrow('access denied')
  })
})

describe('parsePassword', () => {
  it.each([
    undefined,
    '',
    'not json',
    '{"username":"ukpsadmin"}',
    '{"password":""}',
    '{"password":42}',
    'null',
  ])('rejects %s without revealing the secret', (secretString) => {
    expect(() => parsePassword(secretString)).toThrow(
      'The database password secret does not contain a "password" string.',
    )
  })
})

describe('regionFromSecretArn', () => {
  it('reads the region from the ARN', () => {
    expect(regionFromSecretArn(secretArn)).toBe('eu-west-2')
  })
})
