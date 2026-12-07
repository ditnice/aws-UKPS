import { expect, type Locator, type Page } from '@playwright/test'

import type { CodedChoice, PrecisionDate } from './usability-record.data'

/** A question's fieldset, found by its legend (visually hidden when it is the page heading). */
function group(page: Page | Locator, question: string): Locator {
  return page.getByRole('group', { name: question, exact: true })
}

/**
 * Selects a radio or checkbox. The design system's styled label sits on top of the input and
 * intercepts the click, so Playwright's `check()` retries until it times out. Click the input's
 * own label instead, as a user does, then confirm the input is selected.
 */
async function selectControl(input: Locator) {
  const id = await input.getAttribute('id')
  if (!id) {
    throw new Error('The radio or checkbox has no id, so its label cannot be found.')
  }
  await input.page().locator(`label[for="${id}"]`).click()
  await expect(input).toBeChecked()
}

export async function chooseRadio(page: Page | Locator, question: string, option: string) {
  await selectControl(group(page, question).getByRole('radio', { name: option, exact: true }))
}

export async function tickCheckbox(page: Page | Locator, question: string, option: string) {
  await selectControl(group(page, question).getByRole('checkbox', { name: option, exact: true }))
}

/** Chooses the option whose label starts with `{code}: `, as reference-data options do. Their
 * IDs differ between environments, so they are found by code instead. */
export async function selectOptionByCode(select: Locator, code: string) {
  const labels = await select.locator('option').allTextContents()
  const label = labels.find((text) => text.trim().startsWith(`${code}: `))
  if (!label) {
    throw new Error(
      `No option with code ${code} in this select. Is the reference data loaded on this environment?`,
    )
  }
  await select.selectOption({ label: label.trim() })
}

/** Chooses a parent option and, when given, its child, in a hierarchical select. */
export async function chooseCoded(parent: Locator, child: Locator, choice: CodedChoice) {
  await selectOptionByCode(parent, choice.code)
  if (choice.childCode) {
    await selectOptionByCode(child, choice.childCode)
  }
}

/** Answers a date question that asks for an estimated quarter or month, or an actual date. */
export async function fillPrecisionDate(page: Page, question: string, date: PrecisionDate) {
  const fieldset = group(page, question)
  await selectControl(fieldset.getByRole('radio', { name: date.precision, exact: true }))
  // Every precision's inputs are on the page, and only the chosen one's are shown, so there is a
  // Month and a Year for more than one precision. Use the shown ones.
  const part = (label: string) =>
    fieldset.getByLabel(label, { exact: true }).filter({ visible: true })
  if (date.precision === 'Estimated quarter') {
    await part('Quarter').selectOption({ label: date.quarter })
  } else {
    await part('Month').fill(String(date.month))
  }
  await part('Year').fill(String(date.year))
}

/**
 * Opens one page of a record's form, answers it with `answer`, and saves it. Fails with the
 * page's error messages if the save is rejected.
 */
export async function answerPage(
  page: Page,
  recordId: string,
  pageId: string,
  answer: () => Promise<void>,
) {
  const pagePath = `/portal/records/${recordId}/${pageId}`
  console.info(`  ${pageId}`)
  await page.goto(pagePath)
  await expect(page, `The "${pageId}" page should be shown for this record`).toHaveURL(
    new RegExp(`${pagePath}(\\?|$)`),
  )

  await answer()

  await page.getByRole('button', { name: /^Save and continue( to task list)?$/ }).click()
  try {
    await page.waitForURL((url) => url.pathname !== pagePath, { timeout: 30_000 })
  } catch {
    const errors = await page.locator('.form-group__error-message').allInnerTexts()
    throw new Error(
      `Saving the "${pageId}" page failed: ${errors.join('; ') || 'no error message was shown'}`,
    )
  }
}
