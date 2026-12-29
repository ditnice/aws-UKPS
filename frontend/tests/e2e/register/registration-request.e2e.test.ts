import path from 'node:path'

import { type Locator, type Page } from '@playwright/test'

import { errorMessages } from '../../../src/lib/form/errorMessages'
import { expect, test } from '../fixtures/test'
import { uniqueEmail } from '../helpers/test-data'
import { mutatesDataTag, visualTag } from '../helpers/test-environment'
import { RegistrationRequestPage } from '../pages/registration-request.page'

const validDetails = {
  fullName: 'Playwright Requester',
  phoneNumber: '07123456789',
}

const invalidEmail = 'not-an-email'
const invalidPhoneNumber = '123'

// Hides parts of the page that depend on scroll position (see the file).
const screenshotStylePath = path.join(import.meta.dirname, '../helpers/screenshot.css')

/** Compares the whole page with its baseline. Each browser has its own Linux baseline, generated in
 * the Playwright container by `just e2e-update-snapshots`. */
async function expectPageScreenshot(page: Page, name: string, mask: Locator[] = []) {
  await page.evaluate(async () => {
    // Whichever control was used last would otherwise show a focus ring.
    ;(document.activeElement as HTMLElement | null)?.blur()
    /* Firefox shares visited history between contexts, so a link would show as visited or not
     * depending on which tests ran first in the browser. getComputedStyle always gives a link's
     * unvisited colour, so pinning each link to it draws every link as unvisited. */
    for (const link of document.querySelectorAll<HTMLElement>('a[href]')) {
      link.style.color = getComputedStyle(link).color
    }
    window.scrollTo(0, 0)
    await document.fonts.ready
  })
  await expect(page).toHaveScreenshot(name, {
    animations: 'disabled',
    fullPage: true,
    mask,
    stylePath: screenshotStylePath,
  })
}

test.describe('Requesting access without submitting', () => {
  test.use({ readOnly: true })

  test('starts from the start page', async ({ page }) => {
    const registration = new RegistrationRequestPage(page)
    await registration.gotoStart()

    await expect(page.getByRole('heading', { name: 'Before you start' })).toBeVisible()
    await registration.startButton.click()

    await expect(page).toHaveURL('/register-user/provide-details')
    await registration.expectFormLoaded()
  })

  test('goes back to the start page', async ({ page }) => {
    const registration = new RegistrationRequestPage(page)
    await registration.gotoForm()

    await registration.backLink.click()

    await expect(page).toHaveURL('/register-user')
    await expect(registration.startHeading).toBeVisible()
  })

  test('shows an error for every empty field', async ({ page }) => {
    const registration = new RegistrationRequestPage(page)
    await registration.gotoForm()

    await registration.submit()

    await expect(registration.error('organisationId')).toContainText(
      errorMessages.organisationRequired,
    )
    await expect(registration.error('fullName')).toContainText(
      errorMessages.personalFullNameRequired,
    )
    await expect(registration.error('workEmail')).toContainText(
      errorMessages.organisationEmailRequired,
    )
    await expect(registration.error('phoneNumber')).toContainText(
      errorMessages.personalContactNumberRequired,
    )
    for (const field of [registration.fullName, registration.workEmail, registration.phoneNumber]) {
      await expect(field).toHaveAttribute('aria-invalid', 'true')
    }
    await expect(page).toHaveURL('/register-user/provide-details')
  })

  test('shows errors for an email and phone number in the wrong format', async ({ page }) => {
    const registration = new RegistrationRequestPage(page)
    await registration.gotoForm()
    const organisation = await registration.unusedOrganisation()

    await registration.fill({
      organisationId: organisation.id,
      fullName: validDetails.fullName,
      workEmail: invalidEmail,
      phoneNumber: invalidPhoneNumber,
    })
    await registration.submit()

    await expect(registration.error('workEmail')).toContainText(errorMessages.emailFormat)
    await expect(registration.error('phoneNumber')).toContainText(errorMessages.phoneFormat)
    await expect(registration.error('organisationId')).toBeHidden()
    await expect(registration.error('fullName')).toBeHidden()
    await expect(page).toHaveURL('/register-user/provide-details')
  })

  test('clears an error once the field is corrected and the form is submitted again', async ({
    page,
  }) => {
    const registration = new RegistrationRequestPage(page)
    await registration.gotoForm()
    await registration.submit()
    await expect(registration.error('fullName')).toBeVisible()

    // The form validates on submit only, so correcting a field leaves its error until the next submit.
    await registration.fullName.fill(validDetails.fullName)
    await registration.fullName.blur()
    await expect(registration.error('fullName')).toBeVisible()

    await registration.submit()

    await expect(registration.error('fullName')).toBeHidden()
    await expect(registration.fullName).not.toHaveAttribute('aria-invalid', 'true')
    await expect(registration.error('workEmail')).toBeVisible()
  })

  test('shows no summary when the confirmation page is opened directly', async ({ page }) => {
    const registration = new RegistrationRequestPage(page)
    await page.goto('/register-user/request-submitted')

    await expect(registration.submittedHeading).toBeVisible()
    await expect(registration.summaryHeading).toBeHidden()
    await expect(registration.homeButton).toBeVisible()
  })
})

test.describe('Submitting a request for access', { tag: mutatesDataTag }, () => {
  test('submits a request and shows what was sent', async ({ page }) => {
    const registration = new RegistrationRequestPage(page)
    const workEmail = uniqueEmail('register')

    await registration.gotoStart()
    await registration.startButton.click()
    await registration.expectFormLoaded()
    const organisation = await registration.unusedOrganisation()
    await registration.fill({ organisationId: organisation.id, workEmail, ...validDetails })

    const response = await registration.submitAndConfirm()

    expect(await response.json()).toMatchObject({
      organisationName: organisation.name,
      fullName: validDetails.fullName,
      workEmail,
      phoneNumber: validDetails.phoneNumber,
    })
    await expect(registration.summaryHeading).toBeVisible()
    await expect(registration.summaryValue('Organisation')).toHaveText(organisation.name)
    await expect(registration.summaryValue('Full name')).toHaveText(validDetails.fullName)
    await expect(registration.summaryValue('Email address')).toHaveText(workEmail)
    await expect(registration.summaryValue('Contact number')).toHaveText(validDetails.phoneNumber)

    await registration.homeButton.click()
    await expect(page).toHaveURL('/')
  })
})

test.describe('Request access screenshots', { tag: visualTag }, () => {
  test.describe('without submitting', () => {
    test.use({ readOnly: true })

    test('start page', async ({ page }) => {
      await new RegistrationRequestPage(page).gotoStart()
      await expectPageScreenshot(page, 'register-start.png')
    })

    test('empty form', async ({ page }) => {
      await new RegistrationRequestPage(page).gotoForm()
      await expectPageScreenshot(page, 'provide-details-empty.png')
    })

    test('form with every field missing', async ({ page }) => {
      const registration = new RegistrationRequestPage(page)
      await registration.gotoForm()
      await registration.submit()
      await expect(registration.error('phoneNumber')).toBeVisible()

      await expectPageScreenshot(page, 'provide-details-required-errors.png')
    })

    test('form with fields in the wrong format', async ({ page }) => {
      const registration = new RegistrationRequestPage(page)
      await registration.gotoForm()
      const organisation = await registration.unusedOrganisation()
      await registration.fill({
        organisationId: organisation.id,
        fullName: validDetails.fullName,
        workEmail: invalidEmail,
        phoneNumber: invalidPhoneNumber,
      })
      await registration.submit()
      await expect(registration.error('phoneNumber')).toBeVisible()

      // Other specs can rename the organisation.
      await expectPageScreenshot(page, 'provide-details-format-errors.png', [
        registration.organisation,
      ])
    })

    test('completed form', async ({ page }) => {
      const registration = new RegistrationRequestPage(page)
      await registration.gotoForm()
      const organisation = await registration.unusedOrganisation()
      await registration.fill({
        organisationId: organisation.id,
        workEmail: uniqueEmail('register'),
        ...validDetails,
      })

      // The organisation can be renamed by other specs, and the email differs on every run.
      await expectPageScreenshot(page, 'provide-details-completed.png', [
        registration.organisation,
        registration.workEmail,
      ])
    })
  })

  test('request submitted', { tag: mutatesDataTag }, async ({ page }) => {
    const registration = new RegistrationRequestPage(page)
    await registration.gotoForm()
    const organisation = await registration.unusedOrganisation()
    await registration.fill({
      organisationId: organisation.id,
      workEmail: uniqueEmail('register'),
      ...validDetails,
    })
    await registration.submitAndConfirm()
    await expect(registration.summaryHeading).toBeVisible()

    await expectPageScreenshot(page, 'request-submitted.png', [
      registration.summaryValue('Organisation'),
      registration.summaryValue('Email address'),
    ])
  })
})
