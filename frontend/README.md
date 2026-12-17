# Payload Blank Template

This template comes configured with the bare minimum to get started on anything you need.

## Quick start

This template can be deployed directly from our Cloud hosting and it will setup MongoDB and cloud S3 object storage for media.

## Quick Start - local setup

To spin up this template locally, follow these steps:

### Clone

After you click the `Deploy` button above, you'll want to have standalone copy of this repo on your machine. If you've already cloned this repo, skip to [Development](#development).

### Development

1. First [clone the repo](#clone) if you have not done so already
2. `cd my-project && cp .env.example .env` to copy the example environment variables.

3. `pnpm install && pnpm dev` to install dependencies and start the dev server. `pnpm dev` also
   generates the typed API client in `src/client/generated/` from `openapi/UKPS.Api.json`, which the backend build writes.
   That folder is git-ignored. Until it exists, your editor reports errors on imports from
   `@/client/generated`. Run `pnpm generate:api` (or `just regenerate` from the repository root,
   which rebuilds the OpenAPI document first) to create or refresh it without starting the server.
4. open `https://localhost:3000` to open the app in your browser

### Configuration

The Next.js server validates its environment at startup. Set these variables in your
local `.env` file or inject them into the running container. They are not required
when building the standalone image or generating Payload types or import maps.
Validated values are cached, so restart `pnpm dev` after changing `.env`.

| Variable                       | Required | Example                                                              | Description                                                                                                                                                                                                                                                                                                                       |
| ------------------------------ | -------- | -------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `BACKEND_API_BASE_URL`         | Yes      | `https://localhost:7180`                                             | Base URL of the backend API. All API requests are sent to this endpoint. Must not have a query or fragment.                                                                                                                                                                                                                       |
| `BACKEND_API_TIMEOUT_MS`       | No       | `15000`                                                              | Maximum time, in milliseconds, to wait for a backend API response. Must be an integer from 1 to 2147483647. Defaults to 15000 if unset.                                                                                                                                                                                           |
| `COGNITO_ISSUER`               | Yes*     | `https://cognito-idp.eu-west-2.amazonaws.com/eu-west-2_89h3f298h`    | AWS Cognito User Pool issuer URL used to validate authentication tokens. Must not have a trailing slash, query or fragment.                                                                                                                                                                                                       |
| `COGNITO_CLIENT_ID`            | Yes*     | `ioihsfd49fj09wj3f`                                                  | AWS Cognito App Client ID used during authentication and authorization flows.                                                                                                                                                                                                                                                     |
| `AUTHENTICATION_MODE`          | No       | `DEV`                                                                | Controls how authentication is handled by the application. Must be `DEV` or unset. `DEV` means that you will be allowed to access all routes without authentication and is intended for local development and testing only. If this is enabled you will not be able to use the login processes.                                   |
| `ROBOTS_NOINDEX`               | No       | `true`                                                               | `true` or `false` (default). When `true`, every response includes `X-Robots-Tag: noindex, nofollow` so search engines do not index the site. Read at runtime, so it can differ per environment without rebuilding the image.                                                                                                      |
| `FRONTEND_PUBLIC_ORIGIN`       | No       | `https://app.example.com`                                            | Public origin that unsafe proxy requests must come from, without a trailing slash. Defaults to the request URL's origin.                                                                                                                                                                                                          |
| `QA_SUPPORT_EMAIL`             | Yes      | `support@example.com`                                                | Support email address shown to users who need help with their account.                                                                                                                                                                                                                                                            |
| `PAYLOAD_SECRET`               | Yes      | `YOUR_SECRET_HERE`                                                   | Secret used by Payload.                                                                                                                                                                                                                                                                                                           |
| `DATABASE_URL`                 | Yes†     | `postgres://postgres:postgres@127.0.0.1:5432/ukps-payload`           | PostgreSQL connection URL. Takes precedence over the split `DATABASE_*` variables.                                                                                                                                                                                                                                                |
| `DATABASE_HOST`                | No†      | `localhost`                                                          | Database host.                                                                                                                                                                                                                                                                                                                    |
| `DATABASE_NAME`                | No†      | `ukps-payload`                                                       | Database name.                                                                                                                                                                                                                                                                                                                    |
| `DATABASE_PORT`                | No†      | `5432`                                                               | Database port, from 1 to 65535.                                                                                                                                                                                                                                                                                                   |
| `DATABASE_USERNAME`            | No†      | `postgres`                                                           | Database username.                                                                                                                                                                                                                                                                                                                |
| `DATABASE_PASSWORD`            | No†      | `postgres`                                                           | Database password.                                                                                                                                                                                                                                                                                                                |
| `DATABASE_PASSWORD_SECRET_ARN` | No       | `arn:aws:secretsmanager:eu-west-2:123456789012:secret:rds!cluster-…` | Secrets Manager secret holding the database password under `password`, as RDS writes for a managed master user. When set with the split variables, the password is read from it and refreshed every minute, so RDS password rotation needs no restart, and `DATABASE_PASSWORD` is not needed. Ignored when `DATABASE_URL` is set. |

> \* Unless AUTHENTICATION_MODE=DEV
>
> † Set either `DATABASE_URL` or all five split `DATABASE_*` variables, including in `DEV` mode. `DATABASE_PASSWORD_SECRET_ARN` can replace `DATABASE_PASSWORD`.

See [`.env.example`](.env.example) for local values.

#### Example Configuration

```env
BACKEND_API_BASE_URL=https://localhost:7180
BACKEND_API_TIMEOUT_MS=15000
COGNITO_ISSUER=https://cognito-idp.eu-west-2.amazonaws.com/eu-west-2_89h3f298h
COGNITO_CLIENT_ID=ioihsfd49fj09wj3f
AUTHENTICATION_MODE=DEV
QA_SUPPORT_EMAIL=support@example.com
PAYLOAD_SECRET=YOUR_SECRET_HERE
DATABASE_URL=postgres://postgres:postgres@127.0.0.1:5432/ukps-payload
```

### Public content access integration tests

Set `PAYLOAD_TEST_DATABASE_URL` to a disposable PostgreSQL database before running
the public-content access suite. It uses the real collection and global
definitions in a uniquely named schema, then drops only that schema and closes Payload.
It never falls back to the application's `DATABASE_URL`.

```sh
PAYLOAD_TEST_DATABASE_URL=postgres://postgres:postgres@localhost:5432/ukps_test pnpm test:int publicContent
```

### End-to-end tests

Run the Playwright tests against a local instance. Playwright starts `pnpm dev` when an
instance is not already running:

```sh
pnpm test:e2e
```

Run the same tests against the deployed dev environment without starting a local server:

```sh
pnpm test:e2e:dev
```

Set `PLAYWRIGHT_BASE_URL` to target another deployed environment:

```sh
PLAYWRIGHT_BASE_URL=https://example.test pnpm test:e2e
```

Authenticated tests (`*.authenticated.e2e.test.ts`) run as a Super, Champion or Standard
user. Each role signs in with its own `E2E_<ROLE>_EMAIL`, `E2E_<ROLE>_PASSWORD` and
`E2E_<ROLE>_TOTP_SECRET` (for example `E2E_CHAMPION_EMAIL`). Super falls back to
`E2E_USER_EMAIL`, `E2E_USER_PASSWORD` and `E2E_TOTP_SECRET`. `E2E_ORGANISATION_ID` must also be
set, and the Champion and Standard users must belong to that organisation. A role's tests are
skipped when its credentials aren't set. Credentials are only submitted to trusted origins.
The dev environment is trusted by default; set a comma-separated allowlist to trust additional
environments explicitly:

```sh
PLAYWRIGHT_BASE_URL=https://staging.example.test \
PLAYWRIGHT_AUTHENTICATED_ORIGINS=https://dev.ukps.nice.org.uk,https://staging.example.test \
pnpm test:e2e
```

Only add environments controlled by the project to `PLAYWRIGHT_AUTHENTICATED_ORIGINS`.

##### User roles

Every authenticated test or `describe` declares the roles it runs as, using `forRoles` from
`tests/e2e/helpers/roles.ts`. It then runs once in each role's project (`authenticated-super`,
`authenticated-champion`, `authenticated-standard`):

```ts
test.describe('Promoting a user', { tag: forRoles(['Super', 'Champion'], mutatesDataTag) }, () => {
  test('…', async ({ page, userRole }) => {
    // userRole is the role this run is signed in as, for content that differs by role.
  })
})
```

An authenticated test without a role tag fails in the `authenticated-untagged` project. Run one
role with `--project=authenticated-champion`. With dev authentication (`just e2e`), nobody
signs in: each project sets a `ukps_dev_role` cookie, and the backend then acts as that role's
seeded user (`DevAuthenticationClaims.RoleUsers`).

Each role acts on its own organisation, from the `organisationId` fixture, so tests running as
different roles never change the same data. With dev authentication, Super uses organisation 1,
and Champion and Standard use organisation 2. Otherwise each role reads
`E2E_<ROLE>_ORGANISATION_ID`, falling back to `E2E_ORGANISATION_ID`. In organisation 2, tests
running as a Champion change fixed seeded users (`tests/e2e/helpers/subjects.ts`) rather than
whichever user a search finds first.

Access-control tests verify that protected subjects exist using a separate Super session, then
check denial as Champion or Standard. With real authentication, configure the Super credentials
and organisation ID too; its setup runs as a dependency of those role projects. Pre-provision
the following subjects and set their emails (tests never create or change them on deployed
environments):

- `E2E_ACCESS_USER_EMAIL`: an active Standard user, distinct from the caller, in the Standard
  test organisation.
- `E2E_ACCESS_FOREIGN_USER_EMAIL`: an active Standard user in the Super test organisation,
  which must differ from the Champion test organisation and be inaccessible to the Champion.
- `E2E_ACCESS_REQUEST_EMAIL`: a pending registration request in the Standard test organisation.

These checks never skip, so a green run means they ran: missing account or subject configuration
fails the test, as does a configured subject that cannot be verified. DEV-auth runs use dedicated
seeded subjects instead. Subject IDs and missing comparison IDs are verified with read-only API
calls.

What each role can do, and so which roles a test should run as:

| Capability                        | Super   | Champion                  | Standard      |
| --------------------------------- | ------- | ------------------------- | ------------- |
| View records                      | any org | own org                   | own org       |
| Create, edit and discard records  | ✗       | own org                   | own org       |
| Confirm a record or its status    | ✗       | own org                   | own org       |
| Change a record's status          | ✗       | own org                   | own org       |
| "Manage my organisation" link     | ✓       | ✓                         | hidden        |
| Organisation details and users    | any org | own org                   | not permitted |
| Edit organisation details         | any org | own org                   | not permitted |
| Invite a user                     | ✓       | own org                   | not permitted |
| Approve or reject a registration  | ✓       | own org                   | ✗             |
| Change a user's role              | ✓       | own org, not a super user | ✗             |
| Deactivate or reactivate a user   | ✓       | own org                   | ✗             |
| Remove a user (all organisations) | ✓       | ✗                         | ✗             |
| Actions on your own row           | none    | none                      | none          |

Local development normally uses `AUTHENTICATION_MODE=DEV`, so authentication redirects and
authenticated flows run against deployed environments rather than the local server.

#### Docker (Optional)

If you prefer to use Docker for local development instead of a local MongoDB instance, the provided docker-compose.yml file can be used.

To do so, follow these steps:

- Modify the `MONGODB_URL` in your `.env` file to `mongodb://127.0.0.1/<dbname>`
- Modify the `docker-compose.yml` file's `MONGODB_URL` to match the above `<dbname>`
- Run `docker-compose up` to start the database, optionally pass `-d` to run in the background.

## How it works

The Payload config is tailored specifically to the needs of most websites. It is pre-configured in the following ways:

### Collections

See the [Collections](https://payloadcms.com/docs/configuration/collections) docs for details on how to extend this functionality.

- #### Users (Authentication)

  Users are auth-enabled collections that have access to the admin panel.

  For additional help, see the official [Auth Example](https://github.com/payloadcms/payload/tree/3.x/examples/auth) or the [Authentication](https://payloadcms.com/docs/authentication/overview#authentication-overview) docs.

- #### Media

  This is the uploads enabled collection. It features pre-configured sizes, focal point and manual resizing to help you manage your pictures.

### Docker

Alternatively, you can use [Docker](https://www.docker.com) to spin up this template locally. To do so, follow these steps:

1. Follow [steps 1 and 2 from above](#development), the docker-compose file will automatically use the `.env` file in your project root
1. Next run `docker-compose up`
1. Follow [steps 4 and 5 from above](#development) to login and create your first admin user

That's it! The Docker instance will help you get up and running quickly while also standardizing the development environment across your teams.

## Questions

If you have any issues or questions, reach out to us on [Discord](https://discord.com/invite/payload) or start a [GitHub discussion](https://github.com/payloadcms/payload/discussions).

```


```
