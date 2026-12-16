import { expect, test } from '../../fixtures/test'
import { allRoles, forRoles, userRoles } from '../../helpers/roles'
import { mutatesDataTag, signedInEmail } from '../../helpers/test-environment'
import { MePage } from '../../pages/me.page'

test.describe('Edit user details pages', { tag: forRoles(allRoles) }, () => {
  test.describe('Edit user full name screen', () => {
    test.describe('without saving', () => {
      test.use({ readOnly: true })
      test('loads the form', async ({ page }) => {
        const me = new MePage(page)
        await me.goto()
        const edit = await me.changeDetail('fullName')

        await expect(edit.heading).toBeVisible()
        await expect(edit.input).toBeVisible()
        await expect(edit.save).toBeVisible()
      })
      test('shows errors for empty fields', async ({ page }) => {
        const me = new MePage(page)
        await me.goto()
        const edit = await me.changeDetail('fullName')

        await edit.saveValue('')

        await edit.expectInvalid('Enter your full name')
      })
    })
  })

  test.describe('Edit user contact number screen', () => {
    test.describe('without saving', () => {
      test.use({ readOnly: true })
      test('loads the form', async ({ page }) => {
        const me = new MePage(page)
        await me.goto()
        const edit = await me.changeDetail('contactNumber')

        await expect(edit.heading).toBeVisible()
        await expect(edit.input).toBeVisible()
        await expect(edit.save).toBeVisible()
      })
      test('shows errors for empty fields', async ({ page }) => {
        const me = new MePage(page)
        await me.goto()
        const edit = await me.changeDetail('contactNumber')

        await edit.saveValue('')

        await edit.expectInvalid('Enter your contact number')
      })
    })
  })

  test.describe('Edit user email screen', () => {
    test.describe('without saving', () => {
      test.use({ readOnly: true })
      test('loads the form', async ({ page }) => {
        const me = new MePage(page)
        await me.goto()
        const edit = await me.changeEmail()

        await expect(edit.heading).toBeVisible()
        await expect(edit.input).toBeVisible()
        await expect(edit.submit).toBeVisible()
      })
      test('shows errors for empty fields', async ({ page }) => {
        const me = new MePage(page)
        await me.goto()
        const edit = await me.changeEmail()

        await edit.submitEmail('')

        await edit.expectInvalid('Enter your work email address')
      })
    })

    // Changes the email if the duplicate check ever breaks.
    test('shows error for duplicate email', { tag: mutatesDataTag }, async ({ page, userRole }) => {
      const otherRole = userRoles.find((role) => role !== userRole)
      const duplicateEmail = otherRole && signedInEmail(otherRole)
      test.skip(!duplicateEmail, "Needs another role's email")

      const me = new MePage(page)
      await me.goto()
      const edit = await me.changeEmail()

      await edit.submitEmail(duplicateEmail ?? '')

      const message = 'Provided email address conflicts with an existing email.'
      await expect(edit.input).toHaveAttribute('aria-invalid', 'true')
      await expect(edit.fieldError).toContainText(message)
      await expect(edit.formError).toBeHidden()
      await expect(page.getByText(message)).toHaveCount(1)
    })
  })
})
