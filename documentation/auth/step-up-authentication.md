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
    F->>B: POST /reauthenticate { password }
    B->>C: AdminInitiateAuth (signed-in user's username)
    C-->>B: MFA challenge + Session
    B-->>F: 200 { challengeType, authenticationSession }
    U->>F: Enter code from authenticator app / SMS
    F->>B: POST /reauthenticate/verify { authenticationSession, code }
    B->>C: AdminRespondToAuthChallenge
    C-->>B: Tokens (refresh token revoked at once, all discarded)
    B->>P: Store SHA-256 hash of step-up token + expiry on Users row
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
- **Short-lived.** The default is 5 minutes. Set it with
  `Reauthentication:StepUpTokenLifetimeSeconds`, which accepts 30 to 3600.
- **Single use.** The stored token is cleared on every consumption attempt, whatever the
  result. A wrong guess also burns the real token, so the token cannot be brute-forced.
  The only way back is `RestoreStepUpToken`, which the request that consumed a valid token
  calls if its action then fails without changing anything, or if the action only leaves a
  change pending (see `POST /mfa/sms/update` below).
- **One at a time.** Re-authenticating again replaces any earlier token. Revoking the
  user's sessions (`User.RevokeIssuedTokens`) clears it too.
- **Not a sign-in.** Re-authenticating does not record a login, change the current
  organisation or replace the user's session cookies.

The token is stored only as a SHA-256 hash, in `Users.StepUpTokenHash` and
`Users.StepUpTokenExpiresAt`.

## Protecting an endpoint

The check is one call to `IReauthenticationService.TryConsumeStepUpToken`, made from the
controller. The token is read from the `X-Step-Up-Token` header
(`ReauthenticationController.StepUpTokenHeader`).

```csharp
[ApiController]
[Route("account/email")]
[Authorize] // Step-up only adds to normal authentication; it never replaces it.
public class ExampleController : ControllerBase
{
    private readonly IReauthenticationService _reauthenticationService;
    private readonly IExampleService _exampleService;

    // constructor omitted

    /// <summary>
    /// Changes the signed-in user's email address. The user must have just re-authenticated:
    /// send the step-up token from <c>POST /reauthenticate/verify</c> in the
    /// <c>X-Step-Up-Token</c> header.
    /// </summary>
    /// <response code="204">The email address was changed.</response>
    /// <response code="403">The step-up token is missing, wrong, expired or already used.</response>
    [HttpPut(Name = nameof(ChangeEmail))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult> ChangeEmail(
        [FromHeader(Name = ReauthenticationController.StepUpTokenHeader)] string? stepUpToken,
        [FromBody] ChangeEmailCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        // Do this first, before anything is loaded or changed.
        if (
            await _reauthenticationService.TryConsumeStepUpToken(stepUpToken, cancellationToken)
            is not { } consumed
        )
        {
            return Problem(
                type: ReauthenticationController.ReauthenticationRequiredProblemType,
                title: "Re-authentication required.",
                detail: "Confirm your password and authentication code, then try again.",
                statusCode: StatusCodes.Status403Forbidden
            );
        }

        // ... perform the action as normal. If it fails without making its change, call
        // await _reauthenticationService.RestoreStepUpToken(consumed);
        // so the user can retry without re-authenticating (see rule 5).
    }
}
```

### Rules

1. **Keep `[Authorize]`.** `TryConsumeStepUpToken` reads the signed-in user, so it only
   works on an authenticated request.
2. **Consume the token before doing anything else.** `TryConsumeStepUpToken` clears the
   token with a direct `UPDATE` (conditional on the stored hash, not the row version), so
   unrelated changes to the user never make a valid token fail. That `UPDATE` does change
   the `Users` row's `Version` concurrency token, though, so a `User` loaded earlier in
   the request would be stale and its save would fail.
3. **Check the result.** A call to `TryConsumeStepUpToken` that ignores the result does
   not protect anything. Return `403` and make no change when it is `null`.
4. **Call it once per request.** A second call always returns `null`, because the first
   call cleared the token.
5. **Give the token back when the action fails without changing anything.** Body
   validation from `[ApiController]` runs before the action, so a malformed request never
   touches the token. If a check is cheap and has no side effects (for example, "this email
   is already in use"), do it before consuming the token. For a failure after the check,
   such as Cognito refusing the request, pass the `ConsumedStepUpToken` to
   `RestoreStepUpToken` and answer with a status other than `2xx` or `403`: the frontend
   keeps its cookie for those, so the user can retry without re-authenticating. Restore on
   an unexpected exception too (in a `catch` that rethrows). Never restore once the change
   has been made, unless it is only pending and a later step calls `ClearStepUpToken` when
   it completes. Restoring keeps the token's original expiry, and does nothing if the user
   has re-authenticated or had their sessions revoked since.
6. **Document the header** in the action's XML comments and declare the `403` with
   `ProducesResponseType`, so it appears in `backend/openapi/UKPS.Api.json`.
7. **Keep the check in the controller.** The service decides what the action does. The
   controller decides whether the request may run. Do not pass the token into application
   services.

### Response on failure

Return `403 Forbidden` with a `ProblemDetails` whose `type` is
`ReauthenticationController.ReauthenticationRequiredProblemType`
(`urn:ukps:problem:reauthentication-required`), titled `Re-authentication required.`. The
frontend only re-runs the flow for a `403` with that `type`, so any other `403` (for example
the proxy's origin check) is shown as an error instead of looping. Use
the same response for a missing, wrong, expired or reused token. The frontend handles
all four the same way: it runs the re-authentication flow again. Separate responses would
only tell an attacker which case occurred.

## Testing

Controller tests should replace `IReauthenticationService` with a substitute, the same way
`ReauthenticationControllerTests` does:

```csharp
builder.ConfigureServices(services =>
{
    services.RemoveAll<IReauthenticationService>();
    services.AddSingleton(_mockedReauthenticationService);
});
```

At minimum, cover these cases:

- **Valid token.** `TryConsumeStepUpToken` returns a `ConsumedStepUpToken` (its
  constructor is internal, which the test project can see), the action runs, and the
  header value reaches the service:
  `Received().TryConsumeStepUpToken("the-token", Arg.Any<CancellationToken>())`.
- **Invalid or missing token.** `TryConsumeStepUpToken` returns `null`. The response is
  `403`, and the underlying service `DidNotReceive()` the call.
- **Unauthenticated.** The response is `401`, and `TryConsumeStepUpToken` is not called.
- **Action fails.** If the action can fail after the check, `RestoreStepUpToken` receives
  the consumed token. On success it is not called.

Token behaviour (expiry, single use, cross-user use, replacement) is already covered by
`ReauthenticationServiceTests`, so endpoint tests do not need to repeat it.

## Protected endpoints

| Endpoint               | Why                                                   |
| ---------------------- | ----------------------------------------------------- |
| `POST /mfa/update`     | Starts replacing the authenticator app.               |
| `POST /mfa/sms/update` | Changes the phone number used for text message codes. |

Only the start of each change is protected. The matching verify (and resend) endpoints are
not: the change was already authorised, and a mistyped code would otherwise use up the token.

`POST /mfa/sms/update` keeps the token. The user pool keeps the old number until the new one
is verified (`attributes_require_verification_before_update`), so the update only leaves a
change pending. Keeping the token lets the user correct a mistyped number without
re-authenticating. `POST /mfa/sms/verify` calls `ClearStepUpToken` on success, and the
`/backend-api` proxy drops the cookie then. One re-authentication therefore still allows one
completed change.

## Frontend

The flow works without JavaScript, so the token is kept in a cookie rather than in memory.

1. **Guard.** A page that starts a protected change calls
   `requireStepUp(<this page>)` (`frontend/src/app/portal/user/me/confirm-identity/requireStepUp.ts`). With no
   step-up token, it redirects to `/portal/user/me/confirm-identity?returnTo=<this page>`.
   Only entry pages are guarded, so later steps (scanning a QR code, waiting for a text)
   are not cut short when the token expires. A client page is guarded by a `layout.tsx`
   next to it, as `update-sms-mfa/enter-phone-number` is.
2. **Confirm identity.** The page asks for the password (`POST /reauthenticate`), then the
   code for the returned `challengeType` (`POST /reauthenticate/verify`). Both are plain
   forms posting to server actions. The authentication session is kept between the two in
   the httpOnly `step_up_challenge` cookie, scoped to the page's path.
   - Password `400`: field error. `403`: no MFA method. `429`: rate limited.
   - Code `400`: wrong or expired code. After repeated failures the user picks
     **Start again**, which goes back to the password.
3. **Keep the token.** On success the token goes in the `step_up_token` cookie (`httpOnly`,
   `Secure`, `SameSite=Strict`, `Path=/`, expiring with the token) and the user returns to
   `returnTo`, which must be a path on this site.
4. **Send it.** The cookie is never forwarded to the backend as a cookie. It is sent as the
   `X-Step-Up-Token` header, and the cookie is deleted once the backend has answered `2xx` or
   `403`, because the token is single use. Any other answer (a `400` for a mistyped phone
   number, a `5xx`, a timeout) leaves it in place, so the user can retry without
   re-authenticating; the backend still refuses a token that was in fact used.
   - from a server action, with `getStepUpToken()`, then `clearStepUpTokenIfSpent({ response })`;
   - from the browser, by the `/backend-api` proxy, which does this only for the paths in
     its `stepUpTokenPaths` allowlist. It drops any `X-Step-Up-Token` header the browser
     sends itself. The exception is `mfa/sms/update`: the proxy keeps the cookie after a `2xx`
     and deletes it after a `2xx` from `mfa/sms/verify` instead.
5. **Fallback.** If a protected request still returns the re-authentication `403` (check
   with `isReauthenticationRequired` from `frontend/src/lib/auth/step-up/`), for example
   because the token expired while the user was on the page, send the user to the
   confirm-identity page with the same `returnTo`.

To protect another endpoint, add the backend check as above, then add its path to
`stepUpTokenPaths` (if the browser calls it) and guard the page that starts the change.

Both re-authentication endpoints have the same cross-site protection as any other endpoint
that changes data. The Next.js `/backend-api` proxy rejects them when the `Origin` doesn't
match, and the auth cookies are `SameSite=Strict`. They don't need the `X-CSRF-Token`
header, which the backend checks only on `/auth/refresh` and `/auth/sign-out`.
