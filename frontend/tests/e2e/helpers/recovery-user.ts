import { randomInt, randomUUID } from 'node:crypto'

import { Client } from 'pg'

import { createCognitoUser, enableSmsMfa } from './floci'
import { uniqueEmail } from './test-data'
import { requireEnvironmentVariable } from './test-environment'

/** Kept out of the organisations the dev role users belong to, whose user lists other tests read. */
const organisationId = 3

export type RecoveryUser = {
  username: string
  email: string
  password: string
  phoneNumber: string
}

const runSql = async ({ text, values }: { text: string; values: unknown[] }) => {
  const client = new Client({ connectionString: requireEnvironmentVariable('E2E_DATABASE_URL') })
  await client.connect()
  try {
    return await client.query(text, values)
  } finally {
    await client.end()
  }
}

/** An active user with a password and no MFA, who has never signed in. */
export const createRecoveryUser = async (): Promise<RecoveryUser> => {
  const user = {
    username: `cu_${randomUUID()}`,
    email: uniqueEmail('recovery'),
    password: `password-${randomUUID()}`,
    // US 555-01XX numbers are reserved for fiction.
    phoneNumber: `+1${randomInt(200, 1000)}55501${`${randomInt(100)}`.padStart(2, '0')}`,
  }
  // user_type 0 is PharmaUser, status 2 is Active and user_role 0 is Standard.
  await runSql({
    text: `
      WITH new_user AS (
        INSERT INTO ukps.app_user (cognito_username, work_email, full_name, user_type, created_at)
        VALUES ($1, $2, 'Playwright Recovery', 0, now())
        RETURNING id
      )
      INSERT INTO ukps.user_org_memberships
        (user_id, organisation_id, status, user_role, is_selected_as_current_organisation, created_at)
      SELECT id, $3, 2, 0, false, now() FROM new_user`,
    values: [user.username, user.email, organisationId],
  })
  await createCognitoUser(user)
  return user
}

export const addSmsMfa = ({
  user,
  hasAuthenticator,
}: {
  user: RecoveryUser
  hasAuthenticator: boolean
}) => enableSmsMfa({ username: user.username, phoneNumber: user.phoneNumber, hasAuthenticator })

/** Makes the user's reset link look as if it was sent earlier, keeping its configured lifetime. */
export const ageMfaResetLink = async ({
  user,
  minutes,
}: {
  user: RecoveryUser
  minutes: number
}) => {
  const { rowCount } = await runSql({
    text: `
      UPDATE ukps.user_mfa_reset_token t
      SET issued_at = t.issued_at - make_interval(mins => $2),
          expires_at = t.expires_at - make_interval(mins => $2)
      FROM ukps.app_user u
      WHERE u.id = t.user_id AND u.cognito_username = $1`,
    values: [user.username, minutes],
  })
  if (rowCount !== 1) throw new Error('The user has no MFA reset link to age.')
}
