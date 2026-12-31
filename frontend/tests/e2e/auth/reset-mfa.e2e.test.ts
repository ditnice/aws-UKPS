import { createInvalidMfaResetLinkHref } from '../../../src/app/(public)/auth/account-recovery/reset-mfa/invalid-link/navigation'
import { createResetMfaHref } from '../../../src/app/(public)/auth/account-recovery/reset-mfa/navigation'
import { expect, test } from '../fixtures/test'

test.describe('reset MFA without JavaScript', () => {
  test.use({ javaScriptEnabled: false })

  test('shows validation errors', async ({ page }) => {
    await page.goto(createResetMfaHref({ token: 'test-token' }))
    await page.getByRole('button', { name: 'Reset multi-factor authentication' }).click()

    await expect(page.getByText('Enter your password', { exact: true })).toBeVisible()
  })

  test('explains when the link cannot be used', async ({ page }) => {
    await page.goto(createResetMfaHref({ token: 'test-token' }))
    await page.getByLabel('Password', { exact: true }).fill('not-a-real-password')
    await page.getByRole('button', { name: 'Reset multi-factor authentication' }).click()

    await expect(page).toHaveURL(createInvalidMfaResetLinkHref())
    await expect(page.getByRole('heading', { name: 'This link is no longer valid' })).toBeVisible()
  })
})
