# syntax=docker/dockerfile:1.28.0@sha256:bb22d9815c728170f72750f4e5b0d672e06176142e1d602c7e66c050100b7e5b

# Playwright runner for the Docker Compose E2E stack (see docker-compose.yml).
# Browsers are installed from the lockfile's @playwright/test version, so they can't drift.

# Node 24 on Debian 13 "trixie", the same base as the frontend build stage (see
# Dockerfile). Playwright supports Debian 13 for `install --with-deps`.
# checkov:skip=CKV_DOCKER_2: Short-lived test runner; readiness is handled by tests/e2e/scripts/wait-for-stack.mjs.
FROM node:24.24.0-trixie@sha256:d1ad65ef0c4244223de9fb5fb5752cf756231585484fd1de67e1d66e156ca4c5

WORKDIR /app

ENV COREPACK_HOME=/usr/local/share/corepack \
    PLAYWRIGHT_BROWSERS_PATH=/ms-playwright \
    NEXT_TELEMETRY_DISABLED=1

# pnpm 12.13.0, pinned with its sha512 (from the npm registry's dist.integrity); corepack
# verifies the hash on download. Keep this in step with the other frontend Dockerfile.
RUN corepack enable \
    && corepack prepare pnpm@12.13.0+sha512.1e55719bf26e809dce5c5084fdebaa64efb3da9038ae5d68a9f8a68311f1a45841c8c3b76a37298c3b66f6bcc80409a9b7f33c78a7168a3e90fb65a5d8235ae4 --activate \
    && chmod -R a+rX /usr/local/share/corepack

COPY package.json pnpm-lock.yaml pnpm-workspace.yaml ./
COPY patches ./patches
RUN --mount=type=cache,id=pnpm,target=/pnpm/store pnpm install --frozen-lockfile --store-dir /pnpm/store

RUN pnpm exec playwright install --with-deps chromium firefox webkit \
    && chmod -R a+rX /ms-playwright

COPY playwright.config.ts tsconfig.json ./
# The tests use the generated API client (which isn't committed) only through `import type`,
# which Playwright strips when it transpiles them, so the client isn't generated here.
COPY tests/e2e ./tests/e2e
# invite-user.authenticated.e2e.test.ts imports this helper from the app source.
COPY src/app/portal/organisations/[[]id]/_lib/userActionAlert.ts ./src/app/portal/organisations/[id]/_lib/userActionAlert.ts
# search-and-filter-users.authenticated.e2e.test.ts imports the last-active filter presets.
COPY src/app/portal/organisations/[[]id]/_lib/userLabels.ts ./src/app/portal/organisations/[id]/_lib/userLabels.ts
# The me page object builds its URL with the app's own href helper.
COPY src/app/portal/user/me/navigation.ts ./src/app/portal/user/me/navigation.ts
# The MFA reset and account recovery tests build their URLs with the app's own href helpers.
COPY src/app/(public)/auth/account-recovery/reset-mfa/navigation.ts ./src/app/(public)/auth/account-recovery/reset-mfa/navigation.ts
COPY src/app/(public)/auth/account-recovery/reset-mfa/invalid-link/navigation.ts ./src/app/(public)/auth/account-recovery/reset-mfa/invalid-link/navigation.ts
COPY src/app/(public)/auth/account-recovery/navigation.ts ./src/app/(public)/auth/account-recovery/navigation.ts
COPY src/app/(public)/auth/account-recovery/reset-mfa/success/navigation.ts ./src/app/(public)/auth/account-recovery/reset-mfa/success/navigation.ts
COPY src/app/(public)/auth/reset-password/navigation.ts ./src/app/(public)/auth/reset-password/navigation.ts
COPY src/app/(public)/auth/reset-password/confirm/navigation.ts ./src/app/(public)/auth/reset-password/confirm/navigation.ts
COPY src/app/(public)/auth/reset-password/success/navigation.ts ./src/app/(public)/auth/reset-password/success/navigation.ts
COPY src/app/(public)/auth/sign-in/mfa/reset-requested/navigation.ts ./src/app/(public)/auth/sign-in/mfa/reset-requested/navigation.ts
COPY src/app/(public)/auth/sign-in/mfa/setup/navigation.ts ./src/app/(public)/auth/sign-in/mfa/setup/navigation.ts
COPY src/app/(public)/auth/sign-in/mfa/sms/navigation.ts ./src/app/(public)/auth/sign-in/mfa/sms/navigation.ts
COPY src/lib/auth/cookies.ts ./src/lib/auth/cookies.ts
# registration-request.e2e.test.ts checks the form's error messages.
COPY src/lib/form/errorMessages.ts ./src/lib/form/errorMessages.ts
# success-banner.authenticated.e2e.test.ts builds the task list URL with the app's href helper.
COPY src/lib/dynamic-form/links.ts ./src/lib/dynamic-form/links.ts

RUN mkdir -p e2e-results && chmod a+rwx e2e-results

# Matches the test:e2e package scripts; set only after tsx has been installed.
ENV NODE_OPTIONS="--no-deprecation --import=tsx/esm"

USER node

# Run the Playwright binary directly: `pnpm exec` re-verifies node_modules against the
# build-time store (a cache mount that no longer exists) and tries to reinstall as a
# user that can't write to /app/node_modules. `exec` replaces the shell so Playwright
# receives stop signals and can write its reports before exiting. Arguments given to
# `docker compose run playwright …` are passed through to `playwright test` unchanged.
ENTRYPOINT ["sh", "-c", "node tests/e2e/scripts/wait-for-stack.mjs && exec ./node_modules/.bin/playwright test \"$@\"", "--"]
