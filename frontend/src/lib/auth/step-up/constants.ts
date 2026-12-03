// A cookie rather than memory so the flow works without JavaScript. See
// documentation/auth/step-up-authentication.md.
export const stepUpTokenCookieName = 'step_up_token'
export const stepUpTokenHeader = 'X-Step-Up-Token'
// The ProblemDetails type of the backend's 403 when a step-up token is needed. Matches
// ReauthenticationController.ReauthenticationRequiredProblemType.
export const reauthenticationRequiredProblemType = 'urn:ukps:problem:reauthentication-required'
