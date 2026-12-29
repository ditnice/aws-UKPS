import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { CreateRecordCommand } from '@/client/generated'
import { errorMessages, maxRecordTextLength } from '@/lib/form/errorMessages'
import {
  clearSessionScenario,
  sdkThroughFetch,
  stubSessionScenario,
  type SessionScenario,
} from '@/test-utils/sessionScenarios'

import CreateMedicineRecordForm from './CreateMedicineRecordForm'

const mocks = vi.hoisted(() => ({
  push: vi.fn(),
  createRecord: vi.fn(),
  getOrganisationCompanyCodes: vi.fn(),
}))

vi.mock('next/navigation', () => ({
  useRouter: () => ({
    push: mocks.push,
  }),
}))

vi.mock('@/client/generated', async (importOriginal) => {
  const original = await importOriginal<typeof import('@/client/generated')>()
  return {
    ...original,
    createRecord: mocks.createRecord,
    getOrganisationCompanyCodes: mocks.getOrganisationCompanyCodes,
  }
})

const renderComponent = (organisationId = 1) => {
  render(<CreateMedicineRecordForm organisationId={organisationId} />)
}

type FormValues = Omit<CreateRecordCommand, 'organisationId'>

const validFormValues: FormValues = {
  companyCode: 'cc1',
  brandedName: 'test',
  genericNames: ['gn1', 'gn2', 'gn3'],
  otherIdentifiers: ['oi1', 'oi2'],
  recordTitle: 'record-title',
}

const otherIdentifiersLabel = 'Identifier'

const setFieldValue = (label: string, value: string) => {
  fireEvent.change(screen.getByLabelText(label), {
    target: { value },
  })
}

const fillArrayField = (addButtonLabel: string, labelPrefix: string, values: string[]) => {
  values.forEach((value, index) => {
    const label = index === 0 ? labelPrefix : `${labelPrefix} ${index + 1}`

    if (!screen.queryByLabelText(label)) {
      fireEvent.click(screen.getByText(addButtonLabel))
    }

    setFieldValue(label, value)
  })
}

const fillInForm = (formValues: FormValues) => {
  setFieldValue('Company code', formValues.companyCode)

  setFieldValue('Branded name (optional)', formValues.brandedName ?? '')

  fillArrayField('Add another active substance', 'Generic name', formValues.genericNames)

  fillArrayField('Add another identifier', otherIdentifiersLabel, formValues.otherIdentifiers)

  setFieldValue('Record title', formValues.recordTitle)
}

const clickSubmitButton = () => {
  fireEvent.click(screen.getByRole('button', { name: 'Save and continue' }))
}

beforeEach(() => {
  mocks.getOrganisationCompanyCodes.mockResolvedValue({ data: { items: [] } })
  mocks.createRecord.mockResolvedValue({
    error: undefined,
    response: { ok: true },
  })
})

afterEach(() => {
  cleanup()
  vi.clearAllMocks()
})

describe('CreateMedicineRecordForm', () => {
  describe('rendering', () => {
    it('renders the form', () => {
      renderComponent()

      expect(screen.getByRole('button', { name: 'Save and continue' })).toBeDefined()
    })

    it('renders the company code field as a type-ahead', () => {
      renderComponent()

      expect(screen.getByRole('combobox', { name: 'Company code' })).toBeDefined()
    })

    it('renders the default generic name field', () => {
      renderComponent()

      expect(screen.getByLabelText('Generic name')).toBeDefined()
    })

    it('renders the branded name field', () => {
      renderComponent()

      expect(screen.getByLabelText('Branded name (optional)')).toBeDefined()
    })

    it('renders the record title field', () => {
      renderComponent()

      expect(screen.getByLabelText('Record title')).toBeDefined()
    })

    it('does not show an error initially', () => {
      renderComponent()

      expect(screen.queryByText(/unable to create/i)).toBeNull()
    })
  })

  describe('company code', () => {
    it('requires a company code', async () => {
      renderComponent()

      clickSubmitButton()

      await waitFor(() => {
        expect(screen.getByText(errorMessages.companyCodeRequired)).toBeDefined()
      })

      expect(mocks.createRecord).not.toHaveBeenCalled()
    })

    it('rejects a whitespace-only company code', async () => {
      renderComponent()
      fillInForm({ ...validFormValues, companyCode: '   ' })

      clickSubmitButton()

      await waitFor(() => {
        expect(screen.getByText(errorMessages.companyCodeRequired)).toBeDefined()
      })

      expect(mocks.createRecord).not.toHaveBeenCalled()
    })

    it('rejects a company code that is too long', async () => {
      renderComponent()
      fillInForm({ ...validFormValues, companyCode: 'a'.repeat(maxRecordTextLength + 1) })

      clickSubmitButton()

      await waitFor(() => {
        expect(screen.getByText(errorMessages.companyCodeTooLong)).toBeDefined()
      })

      expect(mocks.createRecord).not.toHaveBeenCalled()
    })
  })

  describe('generic names', () => {
    it('allows additional generic names to be added', () => {
      renderComponent()

      fireEvent.click(screen.getByText('Add another active substance'))

      expect(screen.getByLabelText('Generic name 1')).toBeDefined()
      expect(screen.getByLabelText('Generic name 2')).toBeDefined()
    })

    it('allows additional generic names to be removed', () => {
      renderComponent()

      fireEvent.click(screen.getByText('Add another active substance'))

      expect(screen.getByLabelText('Generic name 2')).toBeDefined()

      fireEvent.click(screen.getByRole('button', { name: 'Remove Generic name 2' }))

      expect(screen.queryByLabelText('Generic name 2')).toBeNull()
    })

    it('requires a generic name', async () => {
      renderComponent()

      clickSubmitButton()

      await waitFor(() => {
        expect(screen.getByText(errorMessages.genericNameRequired)).toBeDefined()
      })

      expect(mocks.createRecord).not.toHaveBeenCalled()
    })

    it('rejects duplicate generic names that differ only by case', async () => {
      renderComponent()

      setFieldValue('Company code', validFormValues.companyCode)
      fillArrayField('Add another active substance', 'Generic name', ['duplicate', 'DUPLICATE'])

      clickSubmitButton()

      await waitFor(() => {
        expect(screen.getByText(errorMessages.genericNamesDistinct)).toBeDefined()
      })

      expect(mocks.createRecord).not.toHaveBeenCalled()
    })

    it('rejects duplicate generic names', async () => {
      renderComponent()

      setFieldValue('Company code', validFormValues.companyCode)
      fillArrayField('Add another active substance', 'Generic name', ['duplicate', 'duplicate'])

      clickSubmitButton()

      await waitFor(() => {
        expect(screen.getByText(errorMessages.genericNamesDistinct)).toBeDefined()
      })

      expect(mocks.createRecord).not.toHaveBeenCalled()
    })

    it('does not report blank generic names as repeats', async () => {
      renderComponent()

      setFieldValue('Company code', validFormValues.companyCode)
      fireEvent.click(screen.getByText('Add another active substance'))
      clickSubmitButton()

      await waitFor(() => {
        expect(screen.getAllByText(errorMessages.genericNameRequired)).toHaveLength(2)
      })

      expect(screen.queryByText(errorMessages.genericNamesDistinct)).toBeNull()
      expect(mocks.createRecord).not.toHaveBeenCalled()
    })

    it('reports a repeated generic name on the repeat, alongside the other errors', async () => {
      renderComponent()

      fillArrayField('Add another active substance', 'Generic name', ['duplicate', 'DUPLICATE'])
      clickSubmitButton()

      await waitFor(() => {
        expect(screen.getByText(errorMessages.genericNamesDistinct)).toBeDefined()
      })

      expect(screen.getByText(errorMessages.companyCodeRequired)).toBeDefined()
      expect(screen.getByText(errorMessages.recordTitleRequired)).toBeDefined()
      expect(screen.getByLabelText('Generic name 1').getAttribute('aria-invalid')).not.toBe('true')
      expect(screen.getByLabelText('Generic name 2').getAttribute('aria-invalid')).toBe('true')
      expect(mocks.createRecord).not.toHaveBeenCalled()
    })

    it('rejects a generic name that is too long', async () => {
      renderComponent()
      fillInForm({
        ...validFormValues,
        genericNames: ['gn1', 'a'.repeat(maxRecordTextLength + 1)],
      })

      clickSubmitButton()

      await waitFor(() => {
        expect(screen.getByText(errorMessages.genericNameTooLong)).toBeDefined()
      })

      expect(mocks.createRecord).not.toHaveBeenCalled()
    })
  })

  describe('other names and identifiers', () => {
    it('renders an empty other names and identifiers field', () => {
      renderComponent()

      expect((screen.getByLabelText(otherIdentifiersLabel) as HTMLInputElement).value).toBe('')
    })

    it('allows additional other names and identifiers to be added and removed', () => {
      renderComponent()

      fireEvent.click(screen.getByText('Add another identifier'))

      expect(screen.getByLabelText(`${otherIdentifiersLabel} 2`)).toBeDefined()

      fireEvent.click(screen.getByRole('button', { name: 'Remove Identifier 2' }))

      expect(screen.queryByLabelText(`${otherIdentifiersLabel} 2`)).toBeNull()
    })

    it('sends no other names and identifiers when left blank', async () => {
      renderComponent(123)

      fillInForm({ ...validFormValues, otherIdentifiers: [] })
      fireEvent.click(screen.getByText('Add another identifier'))
      setFieldValue(`${otherIdentifiersLabel} 2`, '   ')
      clickSubmitButton()

      await waitFor(() => {
        expect(mocks.createRecord).toHaveBeenCalled()
      })

      expect(mocks.createRecord).toHaveBeenCalledWith({
        fetch: expect.any(Function),
        body: { organisationId: 123, ...validFormValues, otherIdentifiers: [] },
      })
    })
  })

  describe('branded name', () => {
    it('allows the branded name to be empty', async () => {
      renderComponent()

      fillInForm({
        ...validFormValues,
        brandedName: '',
      })

      clickSubmitButton()

      await waitFor(() => {
        expect(mocks.createRecord).toHaveBeenCalled()
      })
    })
  })

  describe('record title', () => {
    it('requires a record title', async () => {
      renderComponent()

      fillInForm({
        ...validFormValues,
        recordTitle: '',
      })

      clickSubmitButton()

      await waitFor(() => {
        expect(screen.getByText(errorMessages.recordTitleRequired)).toBeDefined()
      })

      expect(mocks.createRecord).not.toHaveBeenCalled()
    })

    it('rejects a record title longer than 100 characters', async () => {
      renderComponent()

      fillInForm({
        ...validFormValues,
        recordTitle: 'a'.repeat(101),
      })

      clickSubmitButton()

      await waitFor(() => {
        expect(screen.getByText(errorMessages.recordTitleTooLong)).toBeDefined()
      })

      expect(mocks.createRecord).not.toHaveBeenCalled()
    })

    it('accepts a record title of exactly 100 characters', async () => {
      renderComponent()

      fillInForm({
        ...validFormValues,
        recordTitle: 'a'.repeat(100),
      })

      clickSubmitButton()

      await waitFor(() => {
        expect(mocks.createRecord).toHaveBeenCalled()
      })
    })
  })

  describe('submission', () => {
    it('sends the entered values to the API', async () => {
      renderComponent(123)

      fillInForm(validFormValues)
      clickSubmitButton()

      await waitFor(() => {
        expect(mocks.createRecord).toHaveBeenCalled()
      })

      expect(mocks.createRecord).toHaveBeenCalledWith({
        fetch: expect.any(Function),
        body: {
          organisationId: 123,
          ...validFormValues,
        },
      })
    })

    it('sends a null branded name when the branded name is left empty', async () => {
      renderComponent(123)

      fillInForm({ ...validFormValues, brandedName: '   ' })
      clickSubmitButton()

      await waitFor(() => {
        expect(mocks.createRecord).toHaveBeenCalled()
      })

      expect(mocks.createRecord).toHaveBeenCalledWith({
        fetch: expect.any(Function),
        body: {
          organisationId: 123,
          ...validFormValues,
          brandedName: null,
        },
      })
    })

    it('sends trimmed values to the API', async () => {
      renderComponent(123)

      fillInForm({
        companyCode: '  cc1  ',
        otherIdentifiers: ['  oi1  '],
        brandedName: '  branded  ',
        genericNames: ['  gn1  '],
        recordTitle: '  record-title  ',
      })
      clickSubmitButton()

      await waitFor(() => {
        expect(mocks.createRecord).toHaveBeenCalled()
      })

      expect(mocks.createRecord).toHaveBeenCalledWith({
        fetch: expect.any(Function),
        body: {
          organisationId: 123,
          companyCode: 'cc1',
          otherIdentifiers: ['oi1'],
          brandedName: 'branded',
          genericNames: ['gn1'],
          recordTitle: 'record-title',
        },
      })
    })

    it("sends a company code chosen from the organisation's suggestions", async () => {
      mocks.getOrganisationCompanyCodes.mockResolvedValue({ data: { items: ['CC1-ALPHA'] } })
      renderComponent(123)

      fillInForm(validFormValues)
      fireEvent.click(await screen.findByRole('option', { name: 'CC1-ALPHA' }))
      clickSubmitButton()

      await waitFor(() => {
        expect(mocks.createRecord).toHaveBeenCalled()
      })

      expect(mocks.getOrganisationCompanyCodes).toHaveBeenCalledWith(
        expect.objectContaining({
          path: { organisationId: 123 },
          query: expect.objectContaining({ Search: 'cc1' }),
        }),
      )
      expect(mocks.createRecord).toHaveBeenCalledWith({
        fetch: expect.any(Function),
        body: expect.objectContaining({ companyCode: 'CC1-ALPHA' }),
      })
    })

    it('navigates to the records page after successful submission', async () => {
      renderComponent(123)

      fillInForm(validFormValues)
      clickSubmitButton()

      await waitFor(() => {
        expect(mocks.push).toHaveBeenCalledWith('/portal/organisations/123/records')
      })
    })

    it('goes to the record task list when the record has a content form', async () => {
      mocks.createRecord.mockResolvedValue({
        data: { recordId: 5, canEditContent: true },
        error: undefined,
        response: { ok: true },
      })
      renderComponent(123)

      fillInForm(validFormValues)
      clickSubmitButton()

      await waitFor(() => {
        expect(mocks.push).toHaveBeenCalledWith('/portal/records/5/task-list?action=draft-saved')
      })
    })

    it('does not show an error after successful submission', async () => {
      renderComponent(123)

      fillInForm(validFormValues)
      clickSubmitButton()

      await waitFor(() => {
        expect(mocks.push).toHaveBeenCalled()
      })

      expect(screen.queryByText(errorMessages.creatingNewRecordError)).toBeNull()
    })

    it('does not navigate when the API request fails', async () => {
      mocks.createRecord.mockResolvedValue({
        error: {},
        response: { ok: false },
      })

      renderComponent(123)

      fillInForm(validFormValues)
      clickSubmitButton()

      await waitFor(() => {
        expect(mocks.createRecord).toHaveBeenCalled()
      })

      expect(mocks.push).not.toHaveBeenCalled()
    })

    it('disables the submit button while the request is in progress', async () => {
      let resolveRequest: (value: unknown) => void = () => {}
      mocks.createRecord.mockReturnValue(
        new Promise((resolve) => {
          resolveRequest = resolve
        }),
      )

      renderComponent()

      fillInForm(validFormValues)
      clickSubmitButton()

      await waitFor(() => {
        expect(
          screen.getByRole('button', { name: 'Save and continue' }).hasAttribute('disabled'),
        ).toBe(true)
      })

      resolveRequest({ error: undefined, response: { ok: true } })

      await waitFor(() => {
        expect(mocks.push).toHaveBeenCalled()
      })
    })

    it('re-enables the submit button when the API request fails', async () => {
      mocks.createRecord.mockResolvedValue({
        error: {},
        response: { ok: false },
      })

      renderComponent()

      fillInForm(validFormValues)
      clickSubmitButton()

      await waitFor(() => {
        expect(screen.getByText(errorMessages.creatingNewRecordError)).toBeDefined()
      })

      expect(
        screen.getByRole('button', { name: 'Save and continue' }).hasAttribute('disabled'),
      ).toBe(false)
    })

    it.each([
      ['company code', 'CompanyCode', 'Company code'],
      ['generic names', 'GenericNames', 'Generic name 1'],
      ['other names and identifiers', 'OtherIdentifiers', `${otherIdentifiersLabel} 1`],
    ])(
      'allows resubmission after correcting %s rejected by the API',
      async (_, errorKey, label) => {
        const apiErrorMessage = 'The API rejected these names'
        mocks.createRecord.mockResolvedValueOnce({
          error: { title: 'Validation failed', errors: { [errorKey]: [apiErrorMessage] } },
          response: { ok: false },
        })

        renderComponent()

        fillInForm(validFormValues)
        clickSubmitButton()

        await waitFor(() => {
          expect(screen.getByText(apiErrorMessage)).toBeDefined()
        })

        setFieldValue(label, 'corrected')

        await waitFor(() => {
          expect(screen.queryByText(apiErrorMessage)).toBeNull()
        })

        clickSubmitButton()

        await waitFor(() => {
          expect(mocks.createRecord).toHaveBeenCalledTimes(2)
        })
      },
    )

    it('shows an error when the API request fails', async () => {
      mocks.createRecord.mockResolvedValue({
        error: {},
        response: { ok: false },
      })

      renderComponent()

      fillInForm(validFormValues)
      clickSubmitButton()

      await waitFor(() => {
        expect(screen.getByText(errorMessages.creatingNewRecordError)).toBeDefined()
      })
    })
  })
})

describe('CreateMedicineRecordForm when the session needs renewing', () => {
  const created = { recordId: 9, canEditContent: true }

  beforeEach(() => {
    mocks.createRecord.mockImplementation(sdkThroughFetch('/backend-api/records'))
  })

  afterEach(() => {
    clearSessionScenario()
  })

  const expectAnswersKept = () => {
    expect(screen.getByLabelText('Company code')).toHaveValue(validFormValues.companyCode)
    expect(screen.getByLabelText('Record title')).toHaveValue(validFormValues.recordTitle)
    expect(screen.getByLabelText('Generic name 3')).toHaveValue('gn3')
  }

  it('creates the record after renewing the session', async () => {
    const backend = stubSessionScenario('renewed', created)
    renderComponent(123)

    fillInForm(validFormValues)
    clickSubmitButton()

    await waitFor(() =>
      expect(mocks.push).toHaveBeenCalledWith('/portal/records/9/task-list?action=draft-saved'),
    )
    expect(backend.successfulWrites()).toBe(1)
  })

  it.each<[SessionScenario, RegExp]>([
    ['expired', /Your session has ended/],
    ['csrfFailed', /could not confirm you are still signed in/],
    ['unavailable', /could not confirm you are still signed in/],
    ['organisationRequired', /you need to choose an organisation/],
    ['stillUnauthorised', /the request was not allowed/],
  ])('keeps the answers and stays on the page when renewal ends %s', async (scenario, message) => {
    stubSessionScenario(scenario, created)
    renderComponent(123)

    fillInForm(validFormValues)
    clickSubmitButton()

    expect(await screen.findByText(message)).toBeInTheDocument()
    expectAnswersKept()
    expect(mocks.push).not.toHaveBeenCalled()
    expect(screen.getByRole('button', { name: 'Save and continue' })).toBeEnabled()
  })

  it('creates the record exactly once when the user saves again after signing in elsewhere', async () => {
    const backend = stubSessionScenario('expired', created)
    renderComponent(123)

    fillInForm(validFormValues)
    clickSubmitButton()
    expect(
      await screen.findByRole('link', { name: /Sign in again \(opens in a new tab\)/ }),
    ).toHaveAttribute('target', '_blank')

    backend.recover()
    clickSubmitButton()

    await waitFor(() =>
      expect(mocks.push).toHaveBeenCalledWith('/portal/records/9/task-list?action=draft-saved'),
    )
    expect(backend.successfulWrites()).toBe(1)
    expect(mocks.createRecord).toHaveBeenCalledTimes(2)
  })

  it.each([
    ['a network error', () => Promise.reject(new TypeError('Failed to fetch'))],
    ['a 504', () => Promise.resolve(new Response(null, { status: 504 }))],
  ])('asks the user to check their records, without retrying, after %s', async (_, response) => {
    const fetchMock = vi.fn<typeof fetch>(response)
    vi.stubGlobal('fetch', fetchMock)
    mocks.createRecord.mockImplementation(async (options: { fetch: typeof fetch }) => {
      try {
        const result = await options.fetch('/backend-api/records', { method: 'POST' })
        return { error: {}, response: result }
      } catch (error) {
        return { error, response: undefined }
      }
    })
    renderComponent(123)

    fillInForm(validFormValues)
    clickSubmitButton()

    expect(await screen.findByText(errorMessages.creatingNewRecordOutcomeUnknown)).toBeDefined()
    expect(screen.getByRole('link', { name: /Check your records/ })).toHaveAttribute(
      'href',
      '/portal/organisations/123/records',
    )
    expectAnswersKept()
    expect(fetchMock).toHaveBeenCalledTimes(1)
    expect(mocks.push).not.toHaveBeenCalled()
  })

  it.each<SessionScenario>([
    'expired',
    'csrfFailed',
    'unavailable',
    'organisationRequired',
    'stillUnauthorised',
  ])('keeps typing in the company code undisturbed when renewal ends %s', async (scenario) => {
    const backend = stubSessionScenario(scenario)
    mocks.getOrganisationCompanyCodes.mockImplementation(
      sdkThroughFetch('/backend-api/records/organisations/123/company-codes'),
    )
    const user = userEvent.setup()
    renderComponent(123)

    const input = screen.getByRole('combobox', { name: 'Company code' })
    await user.type(input, 'cc')
    await waitFor(() => expect(backend.refreshCalls()).toBeGreaterThan(0))
    await user.type(input, '1')

    expect(input).toHaveValue('cc1')
    expect(input).toHaveFocus()
    expect(mocks.push).not.toHaveBeenCalled()
  })
})
