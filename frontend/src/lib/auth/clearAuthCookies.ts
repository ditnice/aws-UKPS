import { cookies } from 'next/headers'
import 'server-only'

import {
  accessTokenCookieName,
  csrfCookieName,
  refreshTokenCookieName,
  refreshTokenCookiePath,
} from './cookies'

// For server actions that end the session: the backend's Set-Cookie headers reach only the Next.js
// server, never the browser. A cookie is only deleted when the path matches the one it was set with;
// the /backend-api proxy rewrites the refresh token's.
export const clearAuthCookies = async () => {
  const myCookies = await cookies()
  myCookies.delete({ name: accessTokenCookieName, path: '/' })
  myCookies.delete({ name: csrfCookieName, path: '/' })
  myCookies.delete({ name: refreshTokenCookieName, path: refreshTokenCookiePath })
}
