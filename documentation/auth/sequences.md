# Cognito auth flows

## User creation

```mermaid
sequenceDiagram
    participant U as User
    participant F as Frontend
    participant B as Backend
    participant P as Postgres
    participant C as Cognito
    participant E as SES
    U->>F: Submit onboarding form
    F->>B: POST /users/onboard
    B->>C: AdminCreateUser (MessageAction=SUPPRESS, no TemporaryPassword)
    Note over C: Cognito generates + holds temp password internally
    C-->>B: User created (FORCE_CHANGE_PASSWORD)
    B->>P: INSERT setup_tokens (hashed token, expiry)
    P-->>B: OK
    B->>E: Send short-lived setup link
    alt SES accepts message
        E-->>B: Accepted
        B-->>F: 200 OK
        E-->>U: Setup email
    else SES rejects message
        E-->>B: Error
        B-->>F: Email delivery error
        Note over B,P: Setup token remains valid for retry
    end
```

## First-time login

```mermaid
sequenceDiagram
    participant U as User
    participant F as Frontend
    participant B as Backend
    participant P as Postgres
    participant C as Cognito
    U->>F: Click setup link (token)
    F->>B: POST /auth/setup (token)
    B->>P: SELECT setup_tokens WHERE valid (validate only)
    P-->>B: Token valid, user identity
    B-->>F: Token valid, prompt for password
    U->>F: Choose permanent password
    F->>B: POST /auth/complete-setup (token + password)
    B->>P: UPDATE setup_tokens SET consumed_at=now() WHERE valid (atomic consume)
    P-->>B: Consumed, user identity
    Note over B,P: If a later Cognito operation fails,<br/>a new setup link must be issued.
    B->>C: AdminSetUserPassword (permanent=true)
    C-->>B: OK (user CONFIRMED)
    B->>C: AdminUpdateUserAttributes (email_verified=true)
    Note over B,C: Redeeming the setup link proves ownership of the email address.
    C-->>B: OK
    B->>C: AdminInitiateAuth (ADMIN_USER_PASSWORD_AUTH)
    C-->>B: Challenge MFA_SETUP + Session
    B->>C: AssociateSoftwareToken (Session)
    C-->>B: TOTP secret + new Session
    B-->>F: TOTP secret / QR code + Session
    Note over U,C: Cognito Session valid 15 min (auth_session_validity).<br/>If it expires here: user re-enters password on regular login page,<br/>MFA_SETUP recurs and a new QR code is issued.<br/>The old authenticator entry must be deleted.
    U->>F: Enter code from authenticator app
    F->>B: POST /auth/verify-mfa (code + Session)
    B->>C: VerifySoftwareToken (code, Session)
    C-->>B: SUCCESS + new Session
    B->>C: AdminRespondToAuthChallenge MFA_SETUP (USERNAME + SECRET_HASH + new Session)
    C-->>B: ID, access, refresh tokens (email_verified=true)
    B-->>F: Set access cookie (Path=/) + refresh cookie (Path=/auth, served as /backend-api/auth)
    Note over B,F: Cookies follow the security contract below.<br/>ID token is not sent to the browser.
    F->>F: Redirect to /portal
    F->>B: GET /api/dashboard (access cookie sent automatically)
    B->>B: Validate access token using the contract below
    B->>P: Query dashboard data for user (sub claim)
    P-->>B: Dashboard data
    B-->>F: 200 dashboard payload
    F-->>U: Render dashboard
```

## Regular login

```mermaid
sequenceDiagram
    participant U as User
    participant F as Frontend
    participant B as Backend
    participant P as Postgres
    participant C as Cognito
    U->>F: Enter work email + password
    F->>B: POST /auth/login
    B->>C: AdminInitiateAuth (ADMIN_USER_PASSWORD_AUTH)
    alt MFA verified (normal case)
        C-->>B: Challenge SOFTWARE_TOKEN_MFA + Session
        B-->>F: Prompt for authenticator code + Session
        U->>F: Enter TOTP code
        F->>B: POST /auth/mfa (code + Session)
        B->>C: AdminRespondToAuthChallenge (USERNAME + SECRET_HASH + code + Session)
        C-->>B: ID, access, refresh tokens
    else MFA never completed (interrupted first-time setup)
        C-->>B: Challenge MFA_SETUP + Session
        B-->>F: Route into MFA enrollment (same UI as first-time setup)
        Note over F,C: Continues as first-time flow from AssociateSoftwareToken
    end
    Note over B,F: After the selected authentication flow completes successfully
    B-->>F: Set access cookie (Path=/) + refresh cookie (Path=/auth, served as /backend-api/auth)
    Note over B,F: Cookies follow the security contract below.<br/>ID token is not sent to the browser.
    F->>F: Redirect to /portal
    F->>B: GET /api/dashboard (access cookie sent automatically)
    B->>B: Validate access token using the contract below
    B->>P: Query dashboard data for user (sub claim)
    P-->>B: Dashboard data
    B-->>F: 200 dashboard payload
    F-->>U: Render dashboard
```

## Session refresh outcomes

The browser renews the session through `POST /backend-api/auth/refresh` (the backend's
`/auth/refresh`), using the shared module `frontend/src/lib/auth/sessionRefresh.ts`. Every caller
gets one of four outcomes:

| Outcome | When | Means |
|---|---|---|
| `renewed` | 200, or another request or tab renewed the session first | Retry the request once |
| `expired` | 401 `RefreshCredentialsRejected`, or no `csrf_token` cookie | The session has ended |
| `csrfFailed` | 401 `CsrfValidationFailed`, and `csrf_token` has not changed | Not proof of expiry |
| `unavailable` | Network error, timeout, 503 or any other response, including an uncoded 401 | Not proof of expiry |

Only `expired` means the session has ended. The backend returns `RefreshCredentialsRejected` for a
missing, expired, revoked or reused refresh token, and 503 when Cognito fails for any other reason,
including throttling, outages and app-client errors.

- One refresh request runs per tab, and tabs take turns through `navigator.locks`.
- Every refresh replaces `csrf_token`, so a changed value means another tab renewed the session.
- A caller stops waiting after a timeout, but the request is never aborted. Cognito rotates the
  refresh token, so abandoning a request it has completed would lose the new one.
- After `expired`, no further refresh is sent until `csrf_token` changes.

## Session refresh on an API request

```mermaid
sequenceDiagram
    participant F as Frontend (session fetch)
    participant B as Backend
    participant C as Cognito
    F->>B: PUT /records/5/pages/indication (expired access cookie)
    B-->>F: 401
    F->>B: POST /auth/refresh (refresh cookie + X-CSRF-Token)
    B->>C: GetTokensFromRefreshToken (refresh token + client credentials)
    alt Refresh token valid
        C-->>B: New ID + access + refresh tokens
        B-->>F: 200, replace access, refresh and CSRF cookies
        Note over B,F: New refresh token retains the original session's<br/>remaining 8-hour lifetime. Previous token has a 10-second grace period.
        F->>B: Retry the request once (new access cookie)
        B-->>F: 200
    else Refresh token missing, expired, revoked or reused
        B-->>F: 401 RefreshCredentialsRejected (outcome: expired)
    else Cognito unavailable or another failure
        B-->>F: 503 (outcome: unavailable)
    end
```

What happens next depends on the caller:

- **Most browser requests** (`browserFetch` in `frontend/src/client/hey-api.ts`) go to sign-in
  with `returnTo` only on `expired`. On any other failure the caller shows an error.
- **Forms holding unsaved answers** (record creation, content form pages and company code
  suggestions) pass `createSessionFetch` per call. It never navigates. A failed save keeps the
  answers and explains why, offering sign-in or organisation selection in a new tab and then
  saving again. A network error or 5xx on record creation asks the user to check their records,
  as the record may already exist.
- **Server Components** cannot store refreshed cookies, so `server-api.ts` redirects a 401 to
  sign-in.

## Session renewal on navigation

The refresh cookie is scoped to `/backend-api/auth`, so the proxy (`frontend/src/proxy.ts`) cannot
renew the session itself. For a portal `GET` or `HEAD` whose access token is missing or has expired
(`ERR_JWT_EXPIRED`) while `csrf_token` exists, it sends the browser to the public recovery page.
Any other failure, such as a bad signature, issuer or client ID, goes to sign-in.

```mermaid
sequenceDiagram
    participant U as Browser
    participant P as Proxy
    participant R as /auth/renew-session
    participant B as Backend
    U->>P: GET /portal/records/5/bnf-chapter (expired access cookie)
    P-->>U: 307 /auth/renew-session?returnTo=/portal/records/5/bnf-chapter
    U->>R: Load page (changes nothing on the server)
    R->>B: POST /backend-api/auth/refresh
    alt renewed
        B-->>R: 200, new cookies
        R->>P: location.replace(returnTo + _session_renewed=1)
        alt Access token usable
            P-->>U: 307 returnTo without the marker
        else Still no usable token
            P-->>U: 307 /auth/renew-session?returnTo=...&attempted=1
            Note over U,R: Shows an error and "Try again".<br/>No automatic attempt, so no loop.
        end
    else expired
        R->>U: location.replace(/auth/sign-in?returnTo=...)
    else csrfFailed or unavailable
        R->>U: Stay: error, "Try again" and a sign-in link
    end
```

The `_session_renewed` marker allows one automatic attempt per navigation. It only suppresses an
attempt and never grants access. A separate visit to the same page has no marker, so it can renew.
`csrf_token` lasts as long as the refresh cookie, but does not prove the session is valid: after the
8-hour limit, recovery finds the session has ended and goes to sign-in.

## Cookie and CSRF security contract

- Authentication cookies must be host-only (no `Domain` attribute), `Secure`,
  `HttpOnly`, and `SameSite=Strict`.
- The access cookie uses `Path=/`. The refresh cookie uses `Path=/auth`, which the
  frontend serves as `/backend-api/auth`, and must not be sent to other endpoints.
- Every state-changing request must include an anti-forgery token and have its
  `Origin` header matched against an exact allowlist. Missing, malformed, or
  untrusted origins must fail closed.
- Logout must revoke the Cognito refresh token and expire both cookies using
  the same path and security attributes with which they were issued.

## Access-token validation contract

- Accept only Cognito access tokens with `token_use=access`; ID tokens must
  never be accepted as API bearer tokens.
- Require the exact configured Cognito issuer and app-client `client_id`.
- Allow only the expected Cognito signing algorithm and validate the token
  lifetime, including `exp` and `nbf` when present.
- Resolve the signing key by `kid` from the configured user pool's HTTPS JWKS
  endpoint. Refresh the JWKS once for an unknown `kid`, then fail closed if the
  key or signature still cannot be validated.
