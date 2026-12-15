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
- **Short-lived.** The default is 5 minutes. Set it with
  `Reauthentication:StepUpTokenLifetimeSeconds`, which accepts 30 to 3600.
- **Single use.** The stored token is cleared on every consumption attempt, whatever the
  result. A wrong guess also burns the real token, so the token cannot be brute-forced.
  The only way back is `RestoreStepUpToken`, which the request that consumed a valid token
  calls if its action then fails without changing anything.
- **One at a time.** Re-authenticating again replaces any earlier token. Revoking the
  user's sessions (`AppDbContext.RevokeIssuedTokens`) deletes it, and a token earned in a
  revoked session is rejected even if it was written after the revocation.
- **Not a sign-in.** Re-authenticating does not record a login, change the current
  organisation or replace the user's session cookies.

The token is stored only as a SHA-256 hash, in the `user_step_up_token` table
(`UserStepUpToken`, one row per user). It is kept off `Users` so issuing or consuming it
never changes the user's row version.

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
2. **Consume the token before doing anything else.** Nothing should be loaded, changed
   or sent before the request is known to be allowed. (Cheap side-effect-free checks are
   the exception, see rule 5.)
3. **Check the result.** A call to `TryConsumeStepUpToken` that ignores the result does
   not protect anything. Return `403` and make no change when it is `null`.
4. **Call it once per request.** A second call always returns `null`, because the first
   call cleared the token.
5. **Give the token back when the action fails without changing anything.** Body
   validation from `[ApiController]` runs before the action, so a malformed request never
   touches the token. If a check is cheap and has no side effects (for example, "this email
   is already in use"), do it before consuming the token. For a failure after the check,
   such as Cognito refusing the request, pass the `ConsumedStepUpToken` to
   `RestoreStepUpToken` and answer with a status other than `2xx` or `403`, so the user can
   retry without re-authenticating. Restore on an unexpected exception too (in a `catch`
   that rethrows). Never restore once the change has been made. Restoring keeps the token's
   original expiry, and does nothing if the user has re-authenticated or had their sessions
   revoked since.
6. **Document the header** in the action's XML comments and declare the `403` with
   `ProducesResponseType`, so it appears in `backend/openapi/UKPS.Api.json`.
7. **Keep the check in the controller.** The service decides what the action does. The
   controller decides whether the request may run. Do not pass the token into application
   services.

### Response on failure

Return `403 Forbidden` with a `ProblemDetails` whose `type` is
`ReauthenticationController.ReauthenticationRequiredProblemType`
(`urn:ukps:problem:reauthentication-required`), titled `Re-authentication required.`, so
the frontend can tell it apart from any other `403`. Use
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
2. Call `requireStepUp({ returnTo })` at the top of the page. It redirects users who have no token.
3. In the page's server action, send `getStepUpToken()` in the header. If there is no token, or
   `isReauthenticationRequired(error)` is true, redirect to
   `getConfirmIdentityPageHref({ returnTo, reason: 'expired' })`. On a `5xx` or no response, if the
   endpoint does not restore the token on an exception, use `reason: 'unknownOutcome'` instead.
4. Call `clearStepUpToken({ path })` when the token is used or rejected, or the outcome is unknown. `path` must be the
   page's own path.

Both re-authentication endpoints have the same cross-site protection as any other endpoint
that changes data. The Next.js `/backend-api` proxy rejects them when the `Origin` doesn't
match, and the auth cookies are `SameSite=Strict`. They don't need the `X-CSRF-Token`
header, which the backend checks only on `/auth/refresh` and `/auth/sign-out`.
