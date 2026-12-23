# Step-up authentication

Some actions are sensitive enough that being signed in is not enough. Examples are
changing the MFA method or the email address. For these actions the user must prove
both factors again (password, then an MFA code) just before the change.

Re-authenticating gives the user a **step-up token**. The protected endpoint consumes
that token. This page explains how the flow works and how to protect a new endpoint.

## How it works

```mermaid
sequenceDiagram
    participant U as User
    participant F as Frontend
    participant B as Backend
    participant P as Postgres
    participant C as Cognito
    U->>F: Start sensitive action
    U->>F: Enter current password
    F->>B: POST /reauthenticate { password, preference? }
    B->>C: AdminInitiateAuth (signed-in user's username)
    C-->>B: MFA challenge + Session
    B-->>F: 200 { challengeType, authenticationSession, alternativeMfaMethods }
    U->>F: Enter code from authenticator app / SMS
    F->>B: POST /reauthenticate/verify { authenticationSession, code, challengeType }
    B->>C: AdminRespondToAuthChallenge
    C-->>B: Tokens (refresh token revoked at once, all discarded)
    B->>P: Upsert SHA-256 hash of step-up token + expiry in user_step_up_token
    B-->>F: 200 { stepUpToken, expiresAt }
    F->>B: Protected request + X-Step-Up-Token header
    B->>P: Compare hash, clear token (single use)
    alt Token valid
        B-->>F: 2xx, action performed
    else Missing, wrong, expired or already used
        B-->>F: 403, nothing changed
    end
```

What the token guarantees:

- **Bound to the user.** The username always comes from the signed-in session, never
  from the request. A token issued to one user is never accepted for another.
- **Bound to the session.** It only works in the session that earned it, so it is useless
  once that session expires, even if the user signs in again. Refreshing the session does
  not affect it: the match is on `auth_time`, the original sign-in time, which Cognito
  keeps when it issues refreshed tokens. A session without an `auth_time` cannot earn or use
  a token.
- **Short-lived.** The default is 5 minutes. Set it with
  `Reauthentication:StepUpTokenLifetimeSeconds`, which accepts 30 to 3600.
- **Single use.** The stored token is cleared on every consumption attempt, whatever the
  result, so a wrong token also burns the real one. The only way back is
  `RestoreStepUpToken`, which the request that consumed a valid token calls if its action
  then fails without changing anything.
- **Not guessable.** The token is 256 random bits. This is the only protection against
  guessing: `GET /reauthenticate/step-up-token` checks a token without consuming it and does
  not limit attempts, so never shorten the token.
- **One at a time.** Re-authenticating again replaces any earlier token. Revoking the
  user's sessions (`AppDbContext.RevokeIssuedTokens`) deletes it, and a token earned in a
  revoked session is rejected even if it was written after the revocation. Signing out
  deletes a token earned in that session, unless the access token has already expired. This
  is best effort: if the delete fails or takes longer than 5 seconds, sign-out still succeeds
  and the token lasts until it expires.
- **Not a sign-in.** Re-authenticating does not record a login, change the current
  organisation or replace the user's session cookies.

The token is stored only as a SHA-256 hash, in the `user_step_up_token` table
(`UserStepUpToken`, one row per user). It is kept off `Users` so issuing or consuming it
never changes the user's row version.

## Protecting an endpoint

The application service that performs the action makes the check, with one call to
`IReauthenticationService.TryConsumeStepUpToken`. Only the service knows which checks are free of
side effects and when the first change happens. The controller deals with HTTP: it reads the
`X-Step-Up-Token` header (`ReauthenticationController.StepUpTokenHeader`), passes the value on and
turns the error into a response. `UserService.ResetUserMfa` is a working example.

In the service:

```csharp
public async Task<Result<ChangeEmailError>> ChangeEmail(
    ChangeEmailCommand command,
    string? stepUpToken,
    CancellationToken cancellationToken
)
{
    // Permission, existence and validation checks come first. They change nothing.
    if (await IsEmailInUse(command.Email, cancellationToken))
    {
        return Result<ChangeEmailError>.Err(new ChangeEmailError.EmailInUse());
    }

    // Then the token, immediately before the first change.
    if (
        await reauthenticationService.TryConsumeStepUpToken(stepUpToken, cancellationToken) is null
    )
    {
        return Result<ChangeEmailError>.Err(new ChangeEmailError.ReauthenticationRequired());
    }

    // ... make the change. Whatever happens from here, the token stays used.
}
```

In the controller:

```csharp
/// <response code="403">The step-up token is missing, wrong, expired or already used.</response>
[HttpPut(Name = nameof(ChangeEmail))]
[Authorize] // Step-up only adds to normal authentication; it never replaces it.
[ProducesResponseType(StatusCodes.Status204NoContent)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
public async Task<ActionResult> ChangeEmail(
    [FromHeader(Name = ReauthenticationController.StepUpTokenHeader)] string? stepUpToken,
    [FromBody] ChangeEmailCommand command,
    CancellationToken cancellationToken
)
{
    var result = await exampleService.ChangeEmail(command, stepUpToken, cancellationToken);

    return result.Match<ActionResult>(
        NoContent,
        err =>
            err.Match<ActionResult>(
                emailInUse: () => Conflict(),
                reauthenticationRequired: () =>
                    Problem(
                        type: ReauthenticationController.ReauthenticationRequiredProblemType,
                        title: "Re-authentication required.",
                        detail: "Confirm your password and authentication code, then try again.",
                        statusCode: StatusCodes.Status403Forbidden
                    )
            )
    );
}
```

### Rules

1. **Keep `[Authorize]`.** `TryConsumeStepUpToken` reads the signed-in user, so it only
   works on an authenticated request.
2. **Consume the token after the checks and immediately before the first change.** The checks must
   have no side effects, and their errors must not tell the caller anything they could not
   otherwise find out, because they are returned without a valid token. Nothing may be changed or
   sent before the token is consumed.
3. **Check the result.** A call to `TryConsumeStepUpToken` that ignores the result does
   not protect anything. Return an error and make no change when it is `null`.
4. **Call it once per request.** A second call always returns `null`, because the first
   call cleared the token.
5. **Do not restore the token once anything may have changed.** It could then be used for a second
   action. With the order in rule 2 there is normally nothing to restore. `RestoreStepUpToken` is
   only for an action that fails after consuming the token and is certain to have changed nothing.
   `IdentityAdministrationService.ChangePassword` is an example: it restores the token only when the
   user can correct the form: the new password is invalid or was used before, or the current password
   is incorrect. The last two are a deliberate exception: the AWS SDK retries failed calls, so they
   could, rarely, follow a first attempt that changed the password, but re-authenticating after
   every mistake would be worse.
   Restoring keeps the token's original expiry, and does nothing if the user has re-authenticated
   or had their sessions revoked since.
6. **Document the header** in the action's XML comments and declare the `403` with
   `ProducesResponseType`, so it appears in `backend/openapi/UKPS.Api.json`.
7. **Keep HTTP out of the service.** It takes the token as a plain string and returns an error
   such as `ReauthenticationRequired`. The header name, status code and problem type belong to the
   controller.
8. **If the change takes two requests, consume the token in the first.** The authenticator app
   update in `IdentityAdministrationService` does this: the first request returns the
   authenticator secret, and the second only works with a code that came from it. Only do this
   when the second request cannot succeed without the first. Cognito removes the user's existing
   authenticator as soon as it creates a secret, so restore the token only when Cognito throttles
   the first request (`TooManyRequests`, `LimitExceeded`). That call uses the no-retry client, so
   a rejection proves no earlier attempt created a secret. Other rejections, such as a revoked
   access token, would fail again on retry, so they bubble up with the token used. When it restores the token, the service returns an error
   (`SetupRejected`), so the controller can say the token was kept (see below). On the frontend,
   call `requireStepUp` only for the first step, as the token is used by the second.
   The SMS phone number update does the same: `InitiateUpdateSmsMultiFactorAuthentication`
   consumes the token, restoring it only when no code was sent, and
   `VerifyUpdateSmsMultiFactorAuthentication` takes no token. Sending a code to another number
   needs a new token, so the user confirms their identity again.
   Known limitation, accepted as low risk: unlike the authenticator secret, a verify code does not
   prove an update was started. `sms/verify/resend` also takes no token, and with no update pending
   Cognito sends the code to the account's current number. Verifying it turns on SMS MFA without
   step-up. Only a number already on the account can be verified this way (`phone_number` requires
   verification before update, and our API only sets a new one after step-up), so the attacker
   would need the user's phone, and the user gets a security notification.

### Response on failure

Return `403 Forbidden` with a `ProblemDetails` whose `type` is
`ReauthenticationController.ReauthenticationRequiredProblemType`
(`urn:ukps:problem:reauthentication-required`), titled `Re-authentication required.`, so
the frontend can tell it apart from any other `403`. Use
the same response for a missing, wrong, expired or reused token. The frontend handles
all four the same way: it runs the re-authentication flow again. Separate responses would
only tell an attacker which case occurred.

If the action failed but restored the token (rule 5), return a `ProblemDetails` whose `type` is
`ReauthenticationController.StepUpTokenRetainedProblemType`
(`urn:ukps:problem:step-up-token-retained`). The authenticator app update returns it with `422`;
the SMS update returns it with `422` or `429` when a code was not sent.
This is the only response that tells the frontend to keep the token. Every other failure,
including a `5xx` or no response, means the token may have been used.

## Testing

Service tests should replace `IReauthenticationService` with a substitute, as the `ResetUserMfa`
tests in `UserServiceTests` do. At minimum, cover these cases:

- **Valid token.** `TryConsumeStepUpToken` returns a `ConsumedStepUpToken` (its constructor is
  internal, which the test project can see) and the action runs.
- **Invalid or missing token.** `TryConsumeStepUpToken` returns `null`. The service returns its
  re-authentication error and nothing has changed.
- **A check fails.** `TryConsumeStepUpToken` is not called.
- **The action fails after the token is consumed.** `RestoreStepUpToken` is not called, unless the
  failure proves nothing changed (rule 5).

Controller tests cover the HTTP side: the header value reaches the service, the re-authentication
error becomes a `403` with the right problem `type` (and any token-retained error its
problem `type`), and an unauthenticated request gets a `401`
without reaching the service.

Token behaviour (expiry, single use, cross-user use, replacement) is already covered by
`ReauthenticationServiceTests`, so endpoint tests do not need to repeat it.

## Frontend

1. Before sending the protected request, ask for the password and call
   `POST /reauthenticate`. `preference` (optional) picks the MFA method when the user has
   more than one.
   - `400`: wrong password.
   - `403`: the user has no MFA method.
   - `429`: rate limited.
2. Show the code prompt for the returned `challengeType`, then call
   `POST /reauthenticate/verify` with `authenticationSession`, `challengeType` (echoed back
   unchanged) and the code. A `400` here means a wrong or expired code. After repeated
   failures, start again from the password. If the user can't use this method, offer
   `alternativeMfaMethods` and restart step 1 with the chosen one as `preference`.
3. Send the protected request with `X-Step-Up-Token: <stepUpToken>`. The token is kept in an
   `httpOnly`, `SameSite=Strict` cookie that expires with it. Its path is the protected page's,
   so it is never sent to another page. Never expose it to browser JavaScript, and delete the
   cookie after use.
4. If the protected request returns `403 Re-authentication required.`, for example because
   the token expired while the user was on the page, go back to step 1.

`/portal/confirm-identity` does steps 1 and 2. To protect another page with it (see `mfa-reset`
for an example):

1. Link to `getConfirmIdentityPageHref({ returnTo })`, not to the page itself, so the user always
   starts with a fresh token.
2. Call `requireStepUp({ returnTo })` at the top of the page. It redirects users who have no token,
   or whose token the backend rejects (`GET /reauthenticate/step-up-token`), for example because
   they signed out and back in while the cookie was still live. That endpoint does not consume the token, so it
   only guards the page: the action must still call `TryConsumeStepUpToken`. If the check itself
   fails, it throws instead, as the token may still be valid.
3. In the page's server action, send `getStepUpToken()` in the header. If there is no token, or
   `isReauthenticationRequired(error)` is true, redirect to
   `getConfirmIdentityPageHref({ returnTo, reason: 'expired' })`. On a `5xx` or no
   response the token may be used and the change partly made, so use `reason: 'unknownOutcome'`.
   If `isStepUpTokenRetained(error)` is true, keep the cookie and show an error on the page so the
   user can retry without confirming their identity again. Don't work this out from the status
   code.
   If the change may have ended the user's session, as `change-password` does, show an error on the
   page instead and keep the cookie: clearing it re-renders the page, which would redirect.
   If the token may be used but retrying cannot help, such as a `404`, clear it and redirect away
   from the protected page. Staying there would ask the user to confirm their identity again.
4. Call `clearStepUpToken({ path })` when the token is used or rejected, or the outcome is unknown
   (except as above). `path` must be the
   page's own path.

Both re-authentication endpoints have the same cross-site protection as any other endpoint
that changes data. The Next.js `/backend-api` proxy rejects them when the `Origin` doesn't
match, and the auth cookies are `SameSite=Strict`. They don't need the `X-CSRF-Token`
header, which the backend checks only on `/auth/refresh` and `/auth/sign-out`.
