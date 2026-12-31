import { type Browser, type Page } from '@playwright/test'

import { createAccountRecoveryHref } from '../../../../src/app/(public)/auth/account-recovery/navigation'
import { buildSignInMfaSetupHref } from '../../../../src/app/(public)/auth/sign-in/mfa/setup/navigation'
import {
  csrfCookieName,
  csrfHeaderName,
  refreshTokenCookieName,
} from '../../../../src/lib/auth/cookies'
import { expect, test } from '../../fixtures/test'
import { assertRefreshTokenAccepted, readQueuedEmails } from '../../helpers/floci'
import {
  addSmsMfa,
  ageMfaResetLink,
  createRecoveryUser,
  type RecoveryUser,
} from '../../helpers/recovery-user'
import { mutatesDataTag } from '../../helpers/test-environment'
import { generateTotp } from '../../helpers/totp'
import { AccountRecoveryPage } from '../../pages/account-recovery.page'

const resetLinksSentTo = async ({ email }: RecoveryUser) =>
  (await readQueuedEmails(email)).flatMap(({ $type, MfaResetLink }) =>
    $type === 'MfaResetRequestEmail' && MfaResetLink ? [MfaResetLink] : [],
  )

const latestResetLink = async (user: RecoveryUser) => {
  const link = (await resetLinksSentTo(user)).at(-1)
  if (!link) throw new Error('No MFA reset link was emailed to the user.')
  return link
}

const withNewBrowserSession = async <T>({
  browser,
  run,
}: {
  browser: Browser
  run: (page: Page) => Promise<T>
}) => {
  const context = await browser.newContext()
  try {
    return await run(await context.newPage())
  } finally {
    await context.close()
  }
}

/** A user whose only MFA method is an authenticator, after a completed first sign-in on `page`. */
const signInNewAuthenticatorUser = async (page: Page) => {
  const user = await createRecoveryUser()
  const recovery = new AccountRecoveryPage(page)
  await recovery.startSignIn(user)
  const totpSecret = await recovery.setUpAuthenticator()
  return { user, totpSecret }
}

const requestResetLink = async ({ page, user }: { page: Page; user: RecoveryUser }) => {
  const recovery = new AccountRecoveryPage(page)
  await recovery.startSignIn(user)
  await recovery.noAuthenticator.click()
  await recovery.expectCheckYourEmail(user)
  return latestResetLink(user)
}

const readRefreshToken = async (page: Page) => {
  const cookies = await page.context().cookies()
  const token = cookies.find(({ name }) => name === refreshTokenCookieName)?.value
  if (!token) throw new Error('The browser has no refresh token cookie.')
  return decodeURIComponent(token)
}

const refreshSession = (page: Page) =>
  page.evaluate(
    async ({ cookieName, headerName }) => {
      const csrfToken = document.cookie
        .split('; ')
        .find((cookie) => cookie.startsWith(`${cookieName}=`))
        ?.slice(cookieName.length + 1)
      const response = await fetch('/backend-api/auth/refresh', {
        method: 'POST',
        headers: { [headerName]: csrfToken ?? '' },
      })
      return { status: response.status, body: await response.text() }
    },
    { cookieName: csrfCookieName, headerName: csrfHeaderName },
  )

test.describe('account recovery without MFA', { tag: mutatesDataTag }, () => {
  // WebKit rejects the Secure sign-in cookies over http (TODO 869).
  test.skip(({ browserName }) => browserName !== 'chromium', 'Sign-in needs https elsewhere')

  test.describe('starting recovery', () => {
    test('emails a link to a user with only an authenticator', async ({ browser, page }) => {
      const { user } = await withNewBrowserSession({ browser, run: signInNewAuthenticatorUser })

      await requestResetLink({ page, user })

      expect(await resetLinksSentTo(user)).toHaveLength(1)
    })

    test('emails a link to a user with only SMS', async ({ browser, page }) => {
      const user = await createRecoveryUser()
      await addSmsMfa({ user, hasAuthenticator: false })
      await withNewBrowserSession({
        browser,
        run: async (firstPage) => {
          const firstSignIn = new AccountRecoveryPage(firstPage)
          await firstSignIn.startSignIn(user)
          await firstSignIn.enterSmsCode(user)
        },
      })

      const recovery = new AccountRecoveryPage(page)
      await recovery.startSignIn(user)
      await recovery.noPhone.click()

      await recovery.expectCheckYourEmail(user)
      expect(await resetLinksSentTo(user)).toHaveLength(1)
    })

    test('offers SMS before emailing a link to a user with both methods', async ({
      browser,
      page,
    }) => {
      const { user } = await withNewBrowserSession({ browser, run: signInNewAuthenticatorUser })
      await addSmsMfa({ user, hasAuthenticator: true })

      const recovery = new AccountRecoveryPage(page)
      await recovery.startSignIn(user)
      await recovery.noAuthenticator.click()
      await expect(recovery.noPhone).toBeVisible()
      expect(await resetLinksSentTo(user)).toHaveLength(0)
      await recovery.noPhone.click()

      await recovery.expectCheckYourEmail(user)
      expect(await resetLinksSentTo(user)).toHaveLength(1)
    })

    test('sends a user who has never signed in to account recovery', async ({ page }) => {
      const user = await createRecoveryUser()
      await addSmsMfa({ user, hasAuthenticator: false })

      const recovery = new AccountRecoveryPage(page)
      await recovery.startSignIn(user)
      await recovery.noPhone.click()

      await expect(page).toHaveURL(createAccountRecoveryHref())
      await expect(
        page.getByRole('heading', { name: 'Contact the support team to recover your account' }),
      ).toBeVisible()
      expect(await readQueuedEmails(user.email)).toHaveLength(0)
    })
  })

  test('resends after 60 seconds, replacing the previous link', async ({ browser, page }) => {
    const { user } = await withNewBrowserSession({ browser, run: signInNewAuthenticatorUser })
    const recovery = new AccountRecoveryPage(page)
    await page.clock.install()
    const firstLink = await requestResetLink({ page, user })

    await page.clock.pauseAt(await page.evaluate(() => Date.now() + 1_000))
    const countdown = page.getByText(/^\s*in \d+ seconds$/)
    const secondsLeft = async () => Number(/\d+/.exec(await countdown.innerText())?.[0])
    const startedAt = await secondsLeft()
    expect(startedAt).toBeGreaterThan(50)
    for (let left = startedAt; left > 0; left -= 1) {
      await expect(countdown).toHaveText(`in ${left} seconds`)
      await expect(recovery.resend).toBeHidden()
      await page.clock.runFor(1_000)
    }
    await expect(recovery.resend).toBeVisible()
    await page.clock.resume()
    await recovery.resend.click()

    await expect(countdown).toBeVisible()
    await expect(recovery.resend).toBeHidden()
    const links = await resetLinksSentTo(user)
    expect(links).toHaveLength(2)
    const [, secondLink] = links
    expect(secondLink).not.toBe(firstLink)

    await withNewBrowserSession({
      browser,
      run: async (linkPage) => {
        const { password } = user
        const linkRecovery = new AccountRecoveryPage(linkPage)
        await linkRecovery.expectLinkRejected({ link: firstLink, password })
        await linkRecovery.resetMfa({ link: secondLink, password })
      },
    })
  })

  test.describe('the emailed link', () => {
    test('can be reopened before the password is entered', async ({ browser, page }) => {
      const { user } = await withNewBrowserSession({ browser, run: signInNewAuthenticatorUser })
      const link = await requestResetLink({ page, user })
      const recovery = new AccountRecoveryPage(page)

      await page.goto(link)
      await expect(recovery.password).toBeVisible()
      await page.goto(link)
      await expect(recovery.password).toBeVisible()

      await recovery.resetMfa({ link, password: user.password })
    })

    test('shows the link expired page after 15 minutes', async ({ browser, page }) => {
      const { user } = await withNewBrowserSession({ browser, run: signInNewAuthenticatorUser })
      const link = await requestResetLink({ page, user })
      await ageMfaResetLink({ user, minutes: 15 })

      await page.goto(link)

      test.fail(true, 'Links last 30 minutes and have no expired page of their own')
      await expect(page.getByRole('heading', { name: /expired/i })).toBeVisible()
    })

    test('cannot be used twice', async ({ browser, page }) => {
      const { user } = await withNewBrowserSession({ browser, run: signInNewAuthenticatorUser })
      const link = await requestResetLink({ page, user })
      const recovery = new AccountRecoveryPage(page)
      await recovery.resetMfa({ link, password: user.password })

      await recovery.expectLinkRejected({ link, password: user.password })

      await page.goto(link)
      test.fail(true, 'Used links still show the password page when opened')
      await recovery.expectInvalidLinkPage()
    })

    test('stops working when the password changes', async ({ browser, page }) => {
      const { user } = await withNewBrowserSession({ browser, run: signInNewAuthenticatorUser })
      const link = await requestResetLink({ page, user })
      const recovery = new AccountRecoveryPage(page)
      const newPassword = `${user.password}-new`
      await recovery.changeForgottenPassword({ email: user.email, newPassword })

      await recovery.expectLinkRejected({ link, password: newPassword })

      await page.goto(link)
      test.fail(true, 'Revoked links still show the password page when opened')
      await recovery.expectInvalidLinkPage()
    })

    test('stops working when the user signs in with MFA', async ({ browser, page }) => {
      const { user, totpSecret } = await withNewBrowserSession({
        browser,
        run: signInNewAuthenticatorUser,
      })
      const link = await requestResetLink({ page, user })
      const recovery = new AccountRecoveryPage(page)
      await recovery.startSignIn(user)
      await recovery.enterSecurityCode(generateTotp(totpSecret))

      test.fail(true, 'Signing in with MFA does not revoke the link')
      await recovery.expectLinkRejected({ link, password: user.password })
    })
  })

  test.describe('the password check', () => {
    test('resets MFA from another browser and ends other sessions', async ({ browser, page }) => {
      // `page` stays signed in throughout, as the user's other device.
      const { user } = await signInNewAuthenticatorUser(page)
      await addSmsMfa({ user, hasAuthenticator: true })
      await assertRefreshTokenAccepted(await readRefreshToken(page))
      const link = await withNewBrowserSession({
        browser,
        run: async (startPage) => {
          const recovery = new AccountRecoveryPage(startPage)
          await recovery.startSignIn(user)
          await recovery.noAuthenticator.click()
          await recovery.noPhone.click()
          await recovery.expectCheckYourEmail(user)
          return latestResetLink(user)
        },
      })

      await withNewBrowserSession({
        browser,
        run: async (linkPage) => {
          const recovery = new AccountRecoveryPage(linkPage)
          await recovery.resetMfa({ link, password: user.password })

          const completedEmails = (await readQueuedEmails(user.email)).filter(
            ({ $type }) => $type === 'MfaResetCompletedEmail',
          )
          expect(completedEmails).toHaveLength(1)
          const refresh = await refreshSession(page)
          expect(refresh.status).toBe(401)
          expect(refresh.body).toContain('RefreshCredentialsRejected')
          await recovery.expectLinkRejected({ link, password: user.password })

          // Being asked to set up MFA shows that both old methods are gone.
          await recovery.startSignIn(user)
          await recovery.setUpAuthenticator()
        },
      })
    })

    test('goes straight to MFA setup', async ({ browser, page }) => {
      const { user } = await withNewBrowserSession({ browser, run: signInNewAuthenticatorUser })
      const link = await requestResetLink({ page, user })
      const recovery = new AccountRecoveryPage(page)
      await recovery.resetMfa({ link, password: user.password })

      test.fail(true, 'The user has to sign in again to set up MFA')
      await expect(page).toHaveURL(buildSignInMfaSetupHref())
    })

    test('lets the user try again after a wrong password', async ({ browser, page }) => {
      const { user } = await withNewBrowserSession({ browser, run: signInNewAuthenticatorUser })
      const link = await requestResetLink({ page, user })
      const recovery = new AccountRecoveryPage(page)
      await page.goto(link)

      await recovery.submitPassword('not-the-password')
      await expect(page.getByText('The password is incorrect')).toBeVisible()

      await recovery.resetMfa({ link, password: user.password })
    })
  })
})
