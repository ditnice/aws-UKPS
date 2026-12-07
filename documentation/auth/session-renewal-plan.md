# Renew the session during portal navigation

Status: implemented on branch `feat/session-renewal` (delivery steps 1-4; Server Action renewal is
a follow-up). Tested locally against the dev Cognito pool, with the access cookie shortened to one
minute: navigation renewal, save retry, two tabs renewing together, and the backend being down all
behave as planned, and Cognito's rejection of a bad refresh token maps to
`RefreshCredentialsRejected`. Still to check: the browser redirect to sign-in after a rejected
refresh, and the release gate below on a deployed environment with a real idle expiry.

## Problem

Users are sent to sign-in while completing the medicine form. Refresh exists, but the form's path
through the app does not reliably trigger it.

1. **Portal navigation never refreshes.** `frontend/src/proxy.ts` sends any missing or expired access
   token (15 min) to sign-in. Each form step ends in `router.push` (`FormPage.tsx`), which goes through
   the proxy. The proxy cannot refresh, because `refresh_token` is scoped to `/backend-api/auth`.
2. **A successful save can hide the expiry.** `browserFetch` (`frontend/src/client/hey-api.ts`) refreshes
   on a 401, but the API uses the default 5 min JWT `ClockSkew`, so it accepts tokens for about 20 min.
   The proxy allows no skew.
3. **Outages look like expiry.** `performBrowserRefresh` returns `false` for a 401, a 5xx and a network
   error alike. `browserFetch` then navigates to sign-in, discarding the answers being saved.

| Token age | Save (API) | Next page (proxy) |
|---|---|---|
| 0-15 min | 200 | OK |
| **15-20 min** | **200, so no refresh** | **Sign-in** |
| 20+ min | 401, refresh, retry OK | OK; without a save first, sign-in |

The switch at 20 min comes from the access cookie, not the token. The backend sets the cookie to expire
after 15 + 5 min (`_accessTokenRefreshThreshold` in `AuthenticationController.cs`), matching the API's
skew. From 15 to 20 min the cookie is present but jose reports `ERR_JWT_EXPIRED`; after 20 min the
cookie is missing. The proxy rule below depends on both cases.

## Goals

- Active users stay signed in, up to the existing 8 h limit.
- A transient failure or an expired session does not discard answers being saved.
- Cookie scopes and the existing CSRF and Origin checks are unchanged. No GET rotates tokens.

## Design

### 1. Shared browser refresh

Move refresh out of `hey-api.ts` into a module under `frontend/src/lib/auth/`, used by `browserFetch`,
the forms and the recovery page. It calls the existing `POST /backend-api/auth/refresh` and returns:

| Outcome | When |
|---|---|
| `renewed` | Refresh succeeded, or another tab renewed first |
| `expired` | Refresh credentials were explicitly rejected, or no `csrf_token` exists (no session) |
| `csrfFailed` | The CSRF check failed and `csrf_token` has not changed |
| `unavailable` | Network error, timeout, 5xx, or any unrecognised response, including an uncoded 401 |

Only `expired` confirms that the session has ended. No status code alone does.

**Backend codes.** CSRF failure and rejected credentials currently both return 401 with no code. Add a
machine-readable code to the refresh response, regenerate the client, and keep the statuses:

- `CsrfValidationFailed`: the CSRF check failed.
- `RefreshCredentialsRejected`: the token is missing, expired, revoked or reused. Check for a missing
  cookie before calling Cognito: today an empty token reaches Cognito, raises `InvalidParameterException`,
  which `SendCognitoAuthRequest` does not catch, and returns 500. Configuration errors, throttling and
  outages must not use this code; Cognito's `NotAuthorizedException` needs care, as it may also cover
  client errors. `RefreshTokenReuseException` does use it, which is why the timeout rules below matter.
  An unexpected challenge response to a refresh is not a rejection either.

Keep these separate from `AuthenticationFailCode`, which `server-api.ts` sends to `/auth/error`.

**Coordination**

- Run refresh under `navigator.locks`, so tabs on the origin take turns. Keep the in-tab single-flight
  guard, which is also the fallback where locks are unavailable.
- Every refresh replaces `csrf_token`, so it marks the session generation. Record it before waiting for
  the lock. If it has changed to another value once the lock is held, return `renewed`.
- After a coded 401, re-read `csrf_token`. If another tab changed it, return `renewed`.
- A changed `csrf_token` does not prove the same user: signing in as another account in another tab
  also changes it. Retries rely on the API's authorisation and organisation checks to reject a request
  made as the wrong user.
- Give refresh its own timeout. Aborting a caller (such as autocomplete) must not abort the shared refresh.

**Timeouts must not lose the rotated token.** Refresh tokens rotate, and the old token has a 10-second
grace period. If the client aborts a refresh after Cognito has rotated the token but before the response
headers arrive, the new `refresh_token` cookie is never stored. Once the grace period ends, the next
refresh raises `RefreshTokenReuseException` and the session ends, so a slow network becomes a sign-out.
Therefore:

- Never abort the refresh request itself. On timeout, stop waiting and return `unavailable`, but let the
  request finish so a late `Set-Cookie` is still applied.
- Hold the lock until that request settles, so no other tab sends the old token meanwhile. A later call
  in the same tab joins the in-flight request rather than starting a new one.
- Keep the timeout generous (15-20 s).

### 2. Recovery page

New public page `/auth/renew-session?returnTo=...`. Loading it changes nothing on the server; its client
code then runs the shared refresh:

- `renewed`: full-document `location.replace` to `returnTo` with the marker below.
- `expired`: `location.replace` to sign-in with `returnTo`.
- `csrfFailed` or `unavailable`: stay, with an accessible error, "Try again" and a sign-in link.

`returnTo` must pass the fixed `getSafeReturnTo` (see Separate changes) and also be a `/portal` path;
otherwise use `/portal`. Always strip the marker from it.

**One automatic attempt per navigation.** The guard travels with the round trip, as a reserved query
parameter on the return URL (for example `_session_renewed=1`). It uses no timer, storage or cookie:

1. Recovery returns to `returnTo` plus the marker.
2. Access token usable: the proxy redirects to the same URL without the marker.
3. Access token still missing or expired: the proxy redirects to recovery with `attempted=1`. Recovery
   does not refresh automatically; it shows the error and "Try again".
4. "Try again" makes one attempt and returns with the marker, so it cannot loop either.

However slow the return is, it cannot start another attempt. A separate visit to the same URL has no
marker, so it can recover. The marker only suppresses an attempt and never grants access.

### 3. Proxy

In `frontend/src/proxy.ts`, redirect to the recovery page only when all of these hold; otherwise keep
the current sign-in redirect:

- the method is GET or HEAD
- the access token is missing, or jose reports `ERR_JWT_EXPIRED`
- `csrf_token` is present

Apply the marker rules above. Bad signatures, issuers, client IDs and configuration errors never attempt
recovery.

`csrf_token` being present only means recovery is worth trying, not that the session is valid. Each
refresh resets the CSRF and refresh cookies to expire 8 h later, but Cognito keeps the original session's
remaining lifetime. After the real 8 h limit the cookie is still present, so the user goes to recovery,
gets `expired` and then sign-in. That extra hop is expected.

Next.js prefetches also pass through the proxy and may be redirected to recovery. That is harmless,
because a prefetch never runs the page's client code, so it cannot start a refresh.

### 4. Keep the forms mounted

"Both medicine forms" means:

- **Record creation:** `CreateMedicineRecordForm.tsx` (`createRecord`).
- **Content form pages:** `FormPage.tsx` (`saveRecordFormPage`).

Their background requests are included, currently `getOrganisationCompanyCodes` through
`lib/form/companyCodeSuggestions.ts`, which both forms use.

**No automatic navigation.** Add a form-specific fetch, passed per call, that shares refresh and the
single retry with `browserFetch` but never navigates. This includes sign-in redirects and the organisation
redirect in `redirectToOrganisationSelection`: after signing in again, a retry can be told to select an
organisation, which would also discard the answers.

**Explicit outcome.** The form fetch reports its outcome separately from the response (for example,
through a callback created for each submission). Forms act on that, never on the HTTP status:

| Outcome | Form behaviour |
|---|---|
| `notNeeded` or `renewed` | Handle the API response as now |
| `expired` | Keep answers; offer sign-in in a new tab, then saving again |
| `csrfFailed` or `unavailable` | Keep answers; say the save did not go through; offer a retry |
| `organisationRequired` | Keep answers; link to select or switch organisation in a new tab |
| `stillUnauthorised` (401 after `renewed`) | Keep answers; show an error and a retry; do not call it expiry |

The original 401 only triggers renewal. Retry the request at most once, and only after `renewed`.

- **Saving:** tell the user to sign in with the same account and organisation. Clear the message on a
  successful retry. Disable saving while a request is in flight.
- **Typing:** background failures leave the fields, focus and save state alone. Suggestions fall back to
  none. After `expired`, stop background renewal attempts until `csrf_token` changes.
- **Duplicates:** a 401 is rejected before the action runs, so retrying it is safe. A network error or 504
  on the save itself is not proof that nothing was saved. Do not retry it automatically. For record
  creation, tell the user to check their records first, as a second POST may create a duplicate.

Other callers of `browserFetch` go to sign-in only on `expired`. Check that they show an error for
`csrfFailed`, `unavailable` and a 401 after renewal, which no longer redirect.

Leaving a page without saving still discards unsaved edits.

### 5. Observability

Log, without tokens or cookie values:

- the backend refresh outcome and code, including the underlying Cognito exception type
- the outcome on the recovery page (`renewed`, `expired`, `csrfFailed`, `unavailable`) and each arrival
  with `attempted=1`
- form fetch outcomes other than `notNeeded`

This shows whether the fix works in production, and a rise in `unavailable` shows a Cognito or network
problem that would otherwise look like users being signed out.

## Separate changes

- **Open redirect in `returnTo` (existing bug, ship first):** `getSafeReturnTo` in `lib/auth/routing.ts`
  only rejects a leading `//`. Browsers treat `/\evil.com` as `//evil.com` and strip tabs and newlines
  inside URLs, so `/\evil.com` and `/<tab>/evil.com` pass the check, and `navigateOnSuccessfulAuth`
  hands them to `location.replace`. **Fixed:** it now parses the value against a fixed base, requires
  the same origin, and rejects a normalised path starting with `//`. An origin check alone is not enough,
  because dot segments keep the origin but normalise to `//`: `/.//evil.com` becomes `//evil.com`. The
  recovery page relies on this fix.
- **Clock skew:** set `ClockSkew` to 30 seconds in `AwsAuthenticationExtensions.cs`. This makes saves
  refresh sooner, but narrows rather than removes the mismatch. Recovery must work without it.
- **Server Actions:** out of scope. The medicine form does not use them. Expired portal actions keep
  failing as they do today until a follow-up renews the session before submission, so the form stays
  mounted and the mutation runs once. Do not replay action POSTs through redirects.

Also out of scope: extending the 8 h limit, a timeout warning, and external links, where
`SameSite=Strict` withholds the cookies and the user still reaches sign-in.

## Tests

- **Backend:** each refresh code and status; missing refresh cookie returns `RefreshCredentialsRejected`
  without calling Cognito; Cognito outage, throttling or a challenge response does not return
  `RefreshCredentialsRejected`; refresh token reuse does.
- **`getSafeReturnTo`:** `//host`, `/\host`, `\\host`, embedded tabs and newlines, encoded forms,
  absolute URLs and other schemes are rejected; normal paths with a query are kept.
- **Shared refresh:** all four outcomes; uncoded 401; timeout; caller abort; concurrent calls; another tab
  renewing before the lock and after a 401; no `navigator.locks`. On timeout, the request is not aborted,
  the lock is held until it settles, and a late success leaves a cookie that the next refresh can use.
- **`hey-api.test.tsx`:** replace tests that expect a sign-in redirect on a network error or a 401 after
  successful renewal.
- **Recovery page and `proxy.test.ts`:** each outcome; unsafe `returnTo`; missing and expired tokens with
  and without `csrf_token`; non-GET; invalid tokens; marker stripped when usable; marked return with no
  usable token goes to `attempted=1` **regardless of elapsed time**; an unmarked visit to the same URL
  can recover; a prefetch redirected to recovery does not trigger a refresh.
- **Both form test files:** answers survive every outcome during a save; no navigation; retry works.
- **Autocomplete in both forms:** no navigation or lost input on any outcome, including organisation
  selection; no repeated renewal after `expired`.

## Release gate

Run in a real browser against real Cognito. Docker E2E uses the DEV auth bypass and cannot cover this.
First reproduce on `main`: a save at 16 min should lead to sign-in. Do this before implementation, as the
diagnosis has not been confirmed at runtime. Setting a dev user pool's access token validity to 5 min
shortens the wait (the skew window stays 5 min).

1. With an expired token: Save and continue, link click, Back and hard reload all land on the intended
   page. Include a prefetched link, since the router may have cached the recovery redirect.
2. With the access cookie not stored and the return delayed by more than 30 seconds: one automatic
   attempt, then the error. No loop. With the cookie usable again, a separate visit to the same URL
   recovers.
3. With refresh delayed past the client timeout but succeeding on the server: the caller sees
   `unavailable`, the late response's cookies are stored, and a refresh more than 10 seconds later
   succeeds.
4. With refresh returning 5xx, timing out or failing CSRF: retry is offered, and neither typing in the
   company code field nor saving either form loses answers.
5. With the refresh token expired or revoked, for **both record creation and a content form page**:
   1. Use an access token the API rejects, enter answers and attempt a save.
   2. Verify that the form stays mounted and offers sign-in in a new tab.
   3. Sign in there with the intended account and select the intended organisation.
   4. Return to the original tab. Verify that all answers are still present.
   5. Retry. Verify that the answers are saved **exactly once**: one successful write request and, for
      creation, one new record in the database.

   Repeat with the retry made before selecting an organisation: the answers must survive. Navigation
   without a save goes to sign-in with `returnTo`.
6. An API refresh racing a navigation refresh, in one tab and across two: both stay signed in, and the
   remaining cookie **can renew again**.
7. Refresh without the CSRF header or from a foreign origin is still rejected.

## Documentation

- Add the navigation flow and the four outcomes to `sequences.md`.
- Correct its refresh cookie path: it says `/auth/refresh`; the backend sets `/auth`, which the
  frontend rewrites to `/backend-api/auth`.
- Update the renewal TODO in `hey-api.ts`.

## Delivery order

0. Reproduce on `main` (see Release gate).
1. Fix `getSafeReturnTo`. It is an existing bug and does not depend on the rest.
2. Backend refresh codes, shared refresh and keeping both forms mounted.
3. Recovery page and proxy change, behind the release gate.
4. Clock skew.
5. Server Action renewal.

Step 3 fixes the reported problem (a save at 15-20 min followed by navigation); step 2 mostly covers
outages and the 20+ min case. To fix the reported problem sooner, step 3 can ship before step 2 with a
conservative recovery page: navigate automatically only on a 200 from refresh, and otherwise stay with
the error, "Try again" and a sign-in link. That needs no backend codes, but users whose session has
really ended click once more to reach sign-in. Switch to the full outcomes once step 2 lands.
