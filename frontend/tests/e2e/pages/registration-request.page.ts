import { expect, type Locator, type Page } from '@playwright/test'

import { devRoleOrganisationIds } from '../helpers/roles'
import { uniqueEmail } from '../helpers/test-data'

export type RegistrationDetails = {
  /** The organisation's option value, its ID. */
  organisationId?: string
  fullName?: string
  workEmail?: string
  phoneNumber?: string
}

export type SummaryKey = 'Organisation' | 'Full name' | 'Email address' | 'Contact number'

/* Tests running as a role edit that role's organisation, e.g. renaming it, so requests that don't
 * need a particular organisation avoid them and the organisation name stays the same mid-test. */
const editedOrganisationIds = new Set(Object.values(devRoleOrganisationIds))

/** The public "Request access to UK PharmaScan" flow: /register-user,
 * /register-user/provide-details and /register-user/request-submitted. */
export class RegistrationRequestPage {
  readonly startHeading: Locator
  readonly startButton: Locator
  readonly formHeading: Locator
  readonly backLink: Locator
  readonly organisation: Locator
  readonly fullName: Locator
  readonly workEmail: Locator
  readonly phoneNumber: Locator
  readonly submitButton: Locator
  readonly submittedHeading: Locator
  readonly summaryHeading: Locator
  readonly homeButton: Locator

  constructor(private readonly page: Page) {
    this.startHeading = page.getByRole('heading', { name: 'Request access to UK PharmaScan' })
    this.startButton = page.getByRole('link', { name: 'Start now' })
    this.formHeading = page.getByRole('heading', { name: 'Provide your details' })
    this.backLink = page.getByRole('link', { name: 'Back', exact: true })
    this.organisation = page.getByLabel('Select the organisation you are requesting access for')
    this.fullName = page.getByLabel('Full name')
    this.workEmail = page.getByLabel('Work email address')
    this.phoneNumber = page.getByLabel('Contact number')
    this.submitButton = page.getByRole('button', { name: 'Submit request' })
    this.submittedHeading = page.getByRole('heading', { name: 'Account request submitted' })
    this.summaryHeading = page.getByRole('heading', { name: 'What you told us' })
    this.homeButton = page.getByRole('link', { name: 'Return to UK PharmaScan home' })
  }

  async gotoStart() {
    await this.page.goto('/register-user')
    await expect(this.startHeading).toBeVisible()
  }

  /** Opens the form and waits for the organisation list, which loads after the page mounts. */
  async gotoForm() {
    await this.page.goto('/register-user/provide-details')
    await this.expectFormLoaded()
  }

  async expectFormLoaded() {
    await expect(this.formHeading).toBeVisible()
    await expect(this.organisation.locator('option').nth(1)).toBeAttached()
  }

  /** The error shown with a field, by the `<name>-error` id the Input and Select components give it. */
  error(name: 'organisationId' | 'fullName' | 'workEmail' | 'phoneNumber'): Locator {
    return this.page.locator(`#${name}-error`)
  }

  /** The value cell of a row in the confirmation page's "What you told us" summary. */
  summaryValue(key: SummaryKey): Locator {
    return this.page
      .locator('dt', { hasText: new RegExp(`^${key}$`) })
      .locator('xpath=following-sibling::dd[1]')
  }

  /** The first organisation in the list that tests running as a role don't edit, as its ID and
   * the name the list shows. */
  async unusedOrganisation(): Promise<{ id: string; name: string }> {
    // Read with locator calls, not evaluateAll: Firefox's page crashes evaluating these options.
    for (const option of await this.organisation.locator('option').all()) {
      const id = await option.getAttribute('value')
      if (id && !editedOrganisationIds.has(id)) {
        return { id, name: ((await option.textContent()) ?? '').trim() }
      }
    }
    throw new Error('No organisation that other tests leave unchanged')
  }

  /** Fills the fields given, leaving the others as they are. Hydration can reset values filled
   * against the server-rendered markup, so this retries until every value has stuck. */
  async fill(details: RegistrationDetails) {
    await expect(async () => {
      if (details.organisationId !== undefined) {
        await this.organisation.selectOption(details.organisationId)
      }
      if (details.fullName !== undefined) await this.fullName.fill(details.fullName)
      if (details.workEmail !== undefined) await this.workEmail.fill(details.workEmail)
      if (details.phoneNumber !== undefined) await this.phoneNumber.fill(details.phoneNumber)

      if (details.organisationId !== undefined) {
        await expect(this.organisation).toHaveValue(details.organisationId, { timeout: 1_000 })
      }
      if (details.fullName !== undefined) {
        await expect(this.fullName).toHaveValue(details.fullName, { timeout: 1_000 })
      }
      if (details.workEmail !== undefined) {
        await expect(this.workEmail).toHaveValue(details.workEmail, { timeout: 1_000 })
      }
      if (details.phoneNumber !== undefined) {
        await expect(this.phoneNumber).toHaveValue(details.phoneNumber, { timeout: 1_000 })
      }
    }).toPass()
  }

  async submit() {
    await this.submitButton.click()
  }

  /** Submits valid details, checks the request was saved and the confirmation page opened, and
   * returns the saved request's response. */
  async submitAndConfirm() {
    const saved = this.page.waitForResponse(
      (response) =>
        response.request().method() === 'POST' &&
        new URL(response.url()).pathname.endsWith('/membership-requests'),
    )
    await this.submit()
    const response = await saved
    expect(response.status(), 'The registration request is saved').toBe(200)
    await expect(this.page).toHaveURL('/register-user/request-submitted')
    await expect(this.submittedHeading).toBeVisible()
    return response
  }
}

/** Requests access to an organisation through the public form, as a new user would, and returns
 * the unique work email the request used. */
export async function requestAccess(page: Page, organisationId: string): Promise<string> {
  const registration = new RegistrationRequestPage(page)
  const workEmail = uniqueEmail('request')
  await registration.gotoForm()
  // Selected by ID, as other tests rename the organisation.
  await expect(
    registration.organisation.locator(`option[value="${organisationId}"]`),
  ).toBeAttached()
  await registration.fill({
    organisationId,
    fullName: 'Playwright Requester',
    workEmail,
    phoneNumber: '07123456789',
  })
  await registration.submitAndConfirm()
  return workEmail
}
