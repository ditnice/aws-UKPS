import { expect, test } from '../fixtures/test'

test.describe('sign-up', () => {
  test('explains when the sign-up link has no setup token', async ({ page }) => {
    await page.goto('/auth/sign-up/initiate')

    await expect(
      page.getByRole('heading', { name: 'There is a problem with your sign-up link' }),
    ).toBeVisible()
    await expect(page.getByText('This sign-up link is missing a setup token.')).toBeVisible()
  })

  test('continues from terms and conditions to password creation', async ({ page }) => {
    await page.goto('/auth/sign-up/terms-and-conditions?setupToken=test-token')

    await page.getByRole('link', { name: 'Accept and continue' }).click()

    await expect(page).toHaveURL('/auth/sign-up/set-password?setupToken=test-token')
    await expect(page.getByRole('heading', { name: 'Create a password' })).toBeVisible()
  })

  test('validates the password before submitting it', async ({ page }) => {
    await page.goto('/auth/sign-up/set-password?setupToken=test-token')

    const password = page.getByLabel('Password', { exact: true })
    const tooShort = page.getByText('Password must be at least 8 characters long')

    // Hydration can reset a value filled against the server-rendered markup, so retry
    // the whole interaction until the client-side validation responds.
    await expect(async () => {
      await password.fill('short')
      await page.getByRole('button', { name: 'Continue' }).click()
      await expect(tooShort).toBeVisible({ timeout: 1_000 })
    }).toPass()

    await expect(password).toHaveAttribute('aria-invalid', 'true')
  })

  test('signs the user in and sends them to MFA setup once the password is created', async ({
    page,
  }) => {
    await page.route('**/backend-api/auth/setup-user', async (route) => {
      await route.fulfill({ json: { workEmail: 'name@example.com' }, status: 200 })
    })
    await page.route('**/backend-api/auth/login', async (route) => {
      await route.fulfill({
        contentType: 'application/problem+json',
        json: {
          authenticationSession: 'test-authentication-session',
          challengeType: 'MultiFactorAuthenticationSetupRequired',
          otpAuthUri: 'otpauth://totp/test?secret=JBSWY3DPEHPK3PXP',
          status: 401,
        },
        status: 401,
      })
    })
    await page.goto('/auth/sign-up/set-password?setupToken=test-token')

    const password = page.getByLabel('Password', { exact: true })

    // Hydration can reset a value filled against the server-rendered markup. Only resubmit while
    // still on the form, as the MFA setup route can take a while to compile in dev.
    await expect(async () => {
      if (await password.isVisible()) {
        await password.fill('fourteen-chars')
        await page.getByRole('button', { name: 'Continue' }).click()
      }
      await expect(page).toHaveURL('/auth/sign-in/mfa/setup', { timeout: 1_000 })
    }).toPass()
  })

  test('sends the user to sign in if signing in with the new password fails', async ({ page }) => {
    await page.route('**/backend-api/auth/setup-user', async (route) => {
      await route.fulfill({ json: { workEmail: 'name@example.com' }, status: 200 })
    })
    await page.route('**/backend-api/auth/login', async (route) => {
      await route.fulfill({ status: 500 })
    })
    await page.goto('/auth/sign-up/set-password?setupToken=test-token')

    const password = page.getByLabel('Password', { exact: true })

    const heading = page.getByRole('heading', { name: 'Create a password' })

    // Hydration can reset a value filled against the server-rendered markup. Only resubmit while
    // still on the form, as the sign-in page also has a password field.
    await expect(async () => {
      if (await heading.isVisible()) {
        await password.fill('fourteen-chars')
        await page.getByRole('button', { name: 'Continue' }).click()
      }
      await expect(page).toHaveURL('/auth/sign-in?passwordSet=true', { timeout: 1_000 })
    }).toPass()

    await expect(page.getByRole('heading', { name: 'Password created' })).toBeVisible()
  })

  test('completes invitation, password, sign-in and MFA setup', async () => {
    test.fixme(true, 'Authenticated dev has no per-user Cognito and database cleanup.')
  })
})
