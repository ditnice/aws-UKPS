/**
 * Creates the Phase B usability-testing medicine records on a deployed environment, through the
 * UI, as a Standard or Champion user (Super users cannot create records). This is not a test and
 * no suite runs it. Run it on demand:
 *
 *   PLAYWRIGHT_BASE_URL=https://dev.ukps.nice.org.uk RECORD_COUNT=5 pnpm seed:usability-records
 *
 * Environment variables:
 * - PLAYWRIGHT_BASE_URL: the environment to create the records on (required).
 * - PLAYWRIGHT_AUTHENTICATED_ORIGINS: must include that origin, unless it is the dev environment.
 * - SEED_ROLE: `Standard` (default) or `Champion`, the user that creates the records.
 * - E2E_<ROLE>_EMAIL, E2E_<ROLE>_PASSWORD, E2E_<ROLE>_TOTP_SECRET: that user's sign-in.
 * - E2E_<ROLE>_ORGANISATION_ID (or E2E_ORGANISATION_ID): the organisation to create them in.
 * - RECORD_COUNT: how many records to create (default 1).
 * - RECORD_NUMBER_FROM: the number of the first record's title suffix, " (P1)" (default 1), to add
 *   more records later without repeating a title.
 *
 * Each record is left as a draft with these tasks completed: names and identifiers, indication
 * details, development background, MHRA procedure and dates, HTA and launch, and both special
 * designation tasks. Clinical trials and service readiness are not started.
 */
import { expect, test, type Page } from '@playwright/test'

import { type UserRole } from '../e2e/helpers/roles'
import { signInRole } from '../e2e/helpers/sign-in-role'
import {
  organisationIdFor,
  requireAuthenticatedTarget,
  roleCredentials,
} from '../e2e/helpers/test-environment'

import {
  answerPage,
  chooseCoded,
  chooseRadio,
  fillPrecisionDate,
  tickCheckbox,
} from './record-form'
import { usabilityRecord as answers } from './usability-record.data'

import type {
  RecordCheckAnswersDto,
  RecordTaskListDto,
  RecordTaskStatus,
} from '../../src/client/generated/types.gen'

const maxTitleLength = 100
const minutesPerRecord = 5

function seedRole(): UserRole {
  const role = process.env.SEED_ROLE?.trim() || 'Standard'
  if (role !== 'Standard' && role !== 'Champion') {
    throw new Error(`SEED_ROLE must be Standard or Champion (Super users cannot create records).`)
  }
  return role
}

function positiveInteger(name: string, fallback: number): number {
  const raw = process.env[name]?.trim()
  if (!raw) return fallback
  const value = Number(raw)
  if (!Number.isSafeInteger(value) || value < 1) {
    throw new Error(`${name} must be a whole number of at least 1, but is "${raw}".`)
  }
  return value
}

const role = seedRole()
const recordCount = positiveInteger('RECORD_COUNT', 1)
const firstNumber = positiveInteger('RECORD_NUMBER_FROM', 1)

const titles = Array.from(
  { length: recordCount },
  (_, index) => `${answers.create.title} (P${firstNumber + index})`,
)
const tooLong = titles.find((title) => title.length > maxTitleLength)
if (tooLong) {
  throw new Error(`"${tooLong}" is longer than ${maxTitleLength} characters, the title limit.`)
}

/** The tasks the script answers, which must end up completed. Every other task is not started. */
const completedTaskIds = new Set([
  'names-and-identifiers',
  'indication-details',
  'development-background',
  'mhra-procedure-and-dates',
  'hta-and-launch',
  'orphan-and-atmp',
  'pim-and-eams',
])

/** The cross-page error the test scenario relies on, from the deliberately clashing UK dates. */
const expectedDateError = 'UK regulatory submission date must be before the UK licence date'

async function createRecord(page: Page, organisationId: string, title: string): Promise<string> {
  await page.goto(`/portal/organisations/${organisationId}/records/create`)
  // The company code is an autocomplete, so its hidden suggestions list also matches the label.
  await page.getByRole('combobox', { name: 'Company code' }).fill(answers.create.companyCode)
  await page.getByLabel('Generic name', { exact: true }).fill(answers.create.genericName)
  await page.getByLabel('Record title', { exact: true }).fill(title)
  await page.getByRole('button', { name: 'Save and continue', exact: true }).click()

  await expect(page).toHaveURL(/\/portal\/records\/\d+\/task-list/)
  const recordId = /\/portal\/records\/(\d+)\/task-list/.exec(new URL(page.url()).pathname)?.[1]
  if (!recordId) {
    throw new Error(`Could not read the new record's ID from ${page.url()}`)
  }
  return recordId
}

async function answerIndicationDetails(page: Page, recordId: string) {
  const a = answers.indicationDetails

  await answerPage(page, recordId, 'indication', async () => {
    await page
      .getByLabel('What is the indication this product is seeking a licence for?', { exact: true })
      .fill(a.indication)
  })
  await answerPage(page, recordId, 'bnf-chapter', async () => {
    await chooseCoded(
      page.getByLabel('Select the BNF chapter for this product', { exact: true }),
      page.getByLabel('Select the BNF subchapter (optional)', { exact: true }),
      a.bnfChapter,
    )
  })
  await answerPage(page, recordId, 'therapeutic-area', async () => {
    for (const [index, area] of a.therapeuticAreas.entries()) {
      const itemLabel = `Therapeutic area ${index + 1}`
      const parent = page.getByLabel(itemLabel, { exact: true })
      if ((await parent.count()) === 0) {
        await page.getByRole('button', { name: 'Add another therapy area' }).click()
      }
      await chooseCoded(
        parent,
        page.getByLabel(`Select the disease or condition (optional), ${itemLabel}`, {
          exact: true,
        }),
        area,
      )
    }
  })
  await answerPage(page, recordId, 'paediatric', () =>
    chooseRadio(page, 'Is this product intended to treat children?', a.paediatric),
  )
  await answerPage(page, recordId, 'cancer', () =>
    chooseRadio(page, 'Is this a product intended to treat cancer?', a.cancer),
  )
  await answerPage(page, recordId, 'rare-disease', () =>
    chooseRadio(page, 'Is this a product intended to treat a rare disease?', a.rareDisease),
  )
  await answerPage(page, recordId, 'formulation', async () => {
    await page
      .getByLabel('What is the formulation?', { exact: true })
      .selectOption({ label: a.formulation })
  })
  await answerPage(page, recordId, 'presentation', async () => {
    await page
      .getByLabel('Describe the presentation of this product (optional)', { exact: true })
      .fill(a.presentation)
  })
  await answerPage(page, recordId, 'mode-of-action', async () => {
    await page
      .getByLabel('What is the mode of action of this product? (optional)', { exact: true })
      .fill(a.modeOfAction)
  })
  await answerPage(page, recordId, 'dose-regimen', async () => {
    await page
      .getByLabel('What is the proposed dose regimen for this product? (optional)', { exact: true })
      .fill(a.doseRegimen)
  })
  await answerPage(page, recordId, 'personalised-medicine', () =>
    chooseRadio(page, 'Is this product a personalised medicine?', a.personalisedMedicine),
  )
  await answerPage(page, recordId, 'technology-status', () =>
    tickCheckbox(page, 'What is the technology status for this product?', a.technologyStatus),
  )
}

async function answerDevelopmentBackground(page: Page, recordId: string) {
  const a = answers.developmentBackground

  await answerPage(page, recordId, 'repurposed-medicine', () =>
    chooseRadio(page, 'Is this product a repurposed medicine?', a.repurposed),
  )
  await answerPage(page, recordId, 'originator', () =>
    chooseRadio(
      page,
      'Is your company the original developer of this product?',
      a.originalDeveloper,
    ),
  )
  await answerPage(page, recordId, 'co-marketing', () =>
    chooseRadio(page, 'Is this product co-marketed?', a.coMarketed),
  )
}

async function answerMhra(page: Page, recordId: string) {
  const a = answers.mhra

  await answerPage(page, recordId, 'uk-market-authorisation', () =>
    chooseRadio(
      page,
      'Select the procedure you currently expect to use for UK authorisation',
      a.procedure,
    ),
  )
  await answerPage(page, recordId, 'uk-submission-date', () =>
    fillPrecisionDate(page, 'What is the UK regulatory submission date?', a.ukSubmissionDate),
  )
  await answerPage(page, recordId, 'uk-licence-date', () =>
    fillPrecisionDate(page, 'What is the UK regulatory licence date?', a.ukLicenceDate),
  )
  await answerPage(page, recordId, 'uk-conditional-approval', () =>
    chooseRadio(page, 'Is conditional approval anticipated in the UK?', a.ukConditionalApproval),
  )
  await answerPage(page, recordId, 'international-recognition', async () => {
    await chooseRadio(page, 'Select the reference regulator', a.referenceRegulator)
    await chooseRadio(page, 'Select the intended route', a.route)
  })
  await answerPage(page, recordId, 'international-submission-date', () =>
    fillPrecisionDate(
      page,
      'What is the International Recognition Procedure submission date?',
      a.internationalSubmissionDate,
    ),
  )
  await answerPage(page, recordId, 'international-licence-date', () =>
    fillPrecisionDate(
      page,
      'What is the International Recognition Procedure regulatory licence date?',
      a.internationalLicenceDate,
    ),
  )
  await answerPage(page, recordId, 'international-conditional-approval', () =>
    chooseRadio(
      page,
      'Is international conditional approval anticipated for this product?',
      a.internationalConditionalApproval,
    ),
  )
}

async function answerHtaAndLaunch(page: Page, recordId: string) {
  const a = answers.htaAndLaunch

  await answerPage(page, recordId, 'hta-submission', async () => {
    await chooseRadio(page, 'Do you intend to submit for a HTA?', a.submitForHta)
    for (const body of a.htaBodies) {
      await tickCheckbox(
        page,
        'Select the submission bodies you intend to submit to for a HTA',
        body,
      )
    }
    await page
      .getByLabel(
        'Add additional details or clarifications, such as any planned differences in the indications submitted to each HTA',
        { exact: true },
      )
      .fill(a.htaDetails)
  })
  await answerPage(page, recordId, 'nice-aligned-pathway', () =>
    chooseRadio(
      page,
      'Do you intend to follow the MHRA/NICE aligned pathway?',
      a.niceAlignedPathway,
    ),
  )
  // The NICE technology appraisal ID is left blank, as the sheet says.
  await answerPage(page, recordId, 'uk-launch-date', () =>
    fillPrecisionDate(page, 'What is the UK commercial launch date?', a.ukLaunchDate),
  )
}

async function answerSpecialDesignation(page: Page, recordId: string) {
  const a = answers.specialDesignation

  await answerPage(page, recordId, 'orphan-status', () =>
    chooseRadio(
      page,
      'Have you or will you apply for orphan medicine status in the EU?',
      a.orphanStatus,
    ),
  )
  await answerPage(page, recordId, 'atmp-classification', () =>
    chooseRadio(page, 'Is this product classified as an ATMP in the EU?', a.atmpClassification),
  )
  // The EAMS pages only follow when PIM designation is granted.
  await answerPage(page, recordId, 'pim-designation', () =>
    chooseRadio(
      page,
      'Do you have, or are you seeking, Medicines and Healthcare Regulatory Agency (MHRA) PIM designation?',
      a.pimDesignation,
    ),
  )
}

/** Checks the record ended up in the state the usability test needs. */
async function verifyRecord(page: Page, recordId: string) {
  const taskListResponse = await page.request.get(`/backend-api/records/${recordId}/task-list`)
  expect(taskListResponse.ok(), 'Loading the task list').toBe(true)
  const taskList = (await taskListResponse.json()) as RecordTaskListDto

  const statuses = Object.fromEntries(
    taskList.sections.flatMap((section) => section.tasks.map((task) => [task.id, task.status])),
  )
  const expected = Object.fromEntries(
    Object.keys(statuses).map((taskId) => [
      taskId,
      (completedTaskIds.has(taskId) ? 'Completed' : 'NotStarted') satisfies RecordTaskStatus,
    ]),
  )
  expect(statuses, 'Task statuses').toEqual(expected)

  const checkAnswersResponse = await page.request.get(
    `/backend-api/records/${recordId}/check-answers`,
  )
  expect(checkAnswersResponse.ok(), 'Loading check your answers').toBe(true)
  const checkAnswers = (await checkAnswersResponse.json()) as RecordCheckAnswersDto
  expect(
    checkAnswers.errors.map((error) => error.message),
    'Check your answers should show the deliberate UK date clash',
  ).toContain(expectedDateError)
}

test(`create ${recordCount} usability-testing record(s)`, async ({ page, baseURL }) => {
  test.setTimeout(recordCount * minutesPerRecord * 60_000)

  requireAuthenticatedTarget(baseURL)
  const credentials = roleCredentials(role)
  if (!credentials) {
    throw new Error(
      `Set E2E_${role.toUpperCase()}_EMAIL, _PASSWORD and _TOTP_SECRET to sign in as the ${role} user.`,
    )
  }
  const organisationId = organisationIdFor(role)
  if (!organisationId) {
    throw new Error(`Set E2E_${role.toUpperCase()}_ORGANISATION_ID or E2E_ORGANISATION_ID.`)
  }

  await signInRole(page, role, credentials, organisationId)

  const created: string[] = []
  for (const title of titles) {
    await test.step(title, async () => {
      const recordId = await createRecord(page, organisationId, title)
      // Logged straight away, so a record left part-done by a failure can be found and discarded.
      console.info(`Created record ${recordId}: ${title}`)

      await answerIndicationDetails(page, recordId)
      await answerDevelopmentBackground(page, recordId)
      await answerMhra(page, recordId)
      await answerHtaAndLaunch(page, recordId)
      await answerSpecialDesignation(page, recordId)
      await verifyRecord(page, recordId)

      created.push(`${title} → ${baseURL}/portal/records/${recordId}/task-list`)
    })
  }

  console.info(`\nCreated ${created.length} record(s):\n${created.join('\n')}`)
})
