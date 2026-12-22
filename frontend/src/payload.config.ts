import path from 'path'
import { fileURLToPath } from 'url'

import { postgresAdapter } from '@payloadcms/db-postgres'
import { lexicalEditor } from '@payloadcms/richtext-lexical'
import { buildConfig } from 'payload'
import sharp from 'sharp'

import { Media } from './collections/Media'
import { Pages } from './collections/Pages'
import { Users } from './collections/Users'
import { getPayloadEnv } from './env/payload'
import { Header } from './globals/Header'
import { createSecretsManagerPasswordProvider } from './lib/database/secretsManagerPassword'
import { migrations } from './migrations'

const filename = fileURLToPath(import.meta.url)
const dirname = path.dirname(filename)

const { connectionString, secret, secretsManagerDatabase } = getPayloadEnv()

// With a password from Secrets Manager, the settings are passed separately: pg lets a
// connection string's password override a password callback.
const pool = secretsManagerDatabase
  ? {
      host: secretsManagerDatabase.host,
      port: secretsManagerDatabase.port,
      database: secretsManagerDatabase.database,
      user: secretsManagerDatabase.user,
      password: createSecretsManagerPasswordProvider(secretsManagerDatabase.passwordSecretArn),
      // The same as sslmode=verify-full: the RDS CA comes from NODE_EXTRA_CA_CERTS.
      ssl: { rejectUnauthorized: true },
    }
  : { connectionString }

export default buildConfig({
  admin: {
    user: Users.slug,
    importMap: {
      baseDir: path.resolve(dirname),
    },
  },
  collections: [Users, Media, Pages],
  editor: lexicalEditor(),
  globals: [Header],
  secret,
  typescript: {
    outputFile: path.resolve(dirname, 'payload-types.ts'),
  },
  db: postgresAdapter({
    pool,
    prodMigrations: migrations,
  }),
  sharp,
  plugins: [],
})
