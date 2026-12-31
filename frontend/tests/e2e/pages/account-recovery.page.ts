import { expect, type Locator, type Page } from '@playwright/test'

import { createInvalidMfaResetLinkHref } from '../../../src/app/(public)/auth/account-recovery/reset-mfa/invalid-link/navigation'
import { createResetMfaSuccessHref } from '../../../src/app/(public)/auth/account-recovery/reset-mfa/success/navigation'
import { createResetPasswordCodeHref } from '../../../src/app/(public)/auth/reset-password/confirm/navigation'
import { createResetPasswordHref } from '../../../src/app/(public)/auth/reset-password/navigation'
import { createPasswordUpdateSuccessHref } from '../../../src/app/(public)/auth/reset-password/success/navigation'
import { buildMfaResetRequestedHref } from '../../../src/app/(public)/auth/sign-in/mfa/reset-requested/navigation'
import { buildSignInMfaSetupHref } from '../../../src/app/(public)/auth/sign-in/mfa/setup/navigation'
import { buildSignInMfaSmsHref } from '../../../src/app/(public)/auth/sign-in/mfa/sms/navigation'
import { accessTokenCookieName } from '../../../src/lib/auth/cookies'
import { readPasswordResetCode, readSmsCode } from '../helpers/floci'
import { type RecoveryUser } from '../helpers/recovery-user'
import { generateTotp } from '../helpers/totp'

import { SignInPage } from './sign-in.page'

export class AccountRecoveryPage {
  readonly noAuthenticator: Locator
  readonly noPhone: Locator
  readonly checkYourEmailHeading: Locator
  readonly resend: Locator
  readonly password: Locator
  readonly invalidLinkHeading: Locator

  constructor(private readonly page: Page) {
    this.noAuthenticator = page.getByText('I do not have access to my authenticator')
    this.noPhone = page.getByText('I do not have access to my phone')
    this.checkYourEmailHeading = page.getByRole('heading', { name: 'Check your email' })
    this.resend = page.getByRole('button', { name: 'Resend link' })
    this.password = page.getByLabel('Password', { exact: true })
    this.invalidLinkHeading = page.getByRole('heading', { name: 'This link is no longer valid' })
  }

  async startSignIn({ email, password }: RecoveryUser) {
    const signInPage = new SignInPage(this.page)
    await signInPage.goto()
    await signInPage.signIn(email, password)
  }

  /** Sets up the authenticator a sign-in without MFA asks for, and returns its secret. */
  async setUpAuthenticator(): Promise<string> {
    await this.page.waitForURL(buildSignInMfaSetupHref())
    const secret = await this.page.getByText(/^[A-Z2-7]{16,}$/).innerText()
    await this.page.getByLabel('Enter your authentication code').fill(generateTotp(secret))
    await this.page.getByRole('button', { name: 'Continue', exact: true }).click()
    await this.expectSignedIn()
    return secret
  }

  async enterSecurityCode(code: string) {
    await this.page.getByLabel('Security code').fill(code)
    await this.page.getByRole('button', { name: 'Continue', exact: true }).click()
    await this.expectSignedIn()
  }

  async enterSmsCode({ phoneNumber }: RecoveryUser) {
    await this.page.waitForURL(buildSignInMfaSmsHref({}))
    const code = await readSmsCode(phoneNumber)
    if (!code) throw new Error('No security code was texted to the user.')
    await this.enterSecurityCode(code)
  }

  // Dev authentication lets anyone into the portal, so the session cookie is what proves sign-in.
  async expectSignedIn() {
    await this.page.waitForURL((url) => url.pathname.startsWith('/portal'))
    const cookies = await this.page.context().cookies()
    expect(cookies.map(({ name }) => name)).toContain(accessTokenCookieName)
  }

  async expectCheckYourEmail({ email }: RecoveryUser) {
    await expect(this.page).toHaveURL(buildMfaResetRequestedHref())
    await expect(this.checkYourEmailHeading).toBeVisible()
    await expect(this.page.getByText(email)).toBeVisible()
  }

  async submitPassword(password: string) {
    // Hydration can reset an input filled against the server-rendered markup.
    await expect(async () => {
      await this.password.fill(password)
      await expect(this.password).toHaveValue(password, { timeout: 1_000 })
    }).toPass()
    await this.page.getByRole('button', { name: 'Reset multi-factor authentication' }).click()
  }

  async resetMfa({ link, password }: { link: string; password: string }) {
    await this.page.goto(link)
    await this.submitPassword(password)
    await expect(this.page).toHaveURL(createResetMfaSuccessHref())
  }

  /** Passes whether the link is refused when opened or only once the password is submitted. */
  async expectLinkRejected({ link, password }: { link: string; password: string }) {
    await this.page.goto(link)
    await expect(this.password.or(this.invalidLinkHeading)).toBeVisible()
    if (await this.password.isVisible()) await this.submitPassword(password)
    await this.expectInvalidLinkPage()
  }

  async expectInvalidLinkPage() {
    await expect(this.page).toHaveURL(createInvalidMfaResetLinkHref())
    await expect(this.invalidLinkHeading).toBeVisible()
  }

  async changeForgottenPassword({ email, newPassword }: { email: string; newPassword: string }) {
    await this.page.goto(createResetPasswordHref())
    const emailInput = this.page.getByLabel('Email address')
    await expect(async () => {
      await emailInput.fill(email)
      await expect(emailInput).toHaveValue(email, { timeout: 1_000 })
    }).toPass()
    await this.page.getByRole('button', { name: 'Send link' }).click()
    await this.page.waitForURL(createResetPasswordCodeHref())

    const code = await readPasswordResetCode(email)
    if (!code) throw new Error('No password reset code was emailed to the user.')
    await this.page.getByLabel('Confirmation code').fill(code)
    await this.page.getByLabel('New Password').fill(newPassword)
    await this.page.getByRole('button', { name: 'Reset password' }).click()
    await expect(this.page).toHaveURL(createPasswordUpdateSuccessHref())
  }
}
