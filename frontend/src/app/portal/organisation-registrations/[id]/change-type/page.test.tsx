import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getOrganisationRegistration } from '@/client/generated'

import ChangeOrganisationType from './page'

vi.mock('@/client/generated', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/client/generated')>()

  return {
    ...actual,
    getOrganisationRegistration: vi.fn(),
  }
})

vi.mock('@/client/server-api', () => ({
  createServerApiClient: vi.fn(() => Promise.resolve({})),
}))

vi.mock('next/navigation', async () => {
  const navigation = await import('@/test-utils/nextNavigation')

  return {
    ...navigation,
    useSearchParams: vi.fn(() => new URLSearchParams()),
  }
})

const registration = {
  organisationName: 'Example Organisation',
  scope: 'TreatmentMedicines',
  permittedActions: ['ChangeScope'],
  scopeChangeOptions: ['PreventativeVaccines', 'TreatmentMedicinesAndPreventativeVaccines'],
}

async function renderPage(id: string = '123') {
  render(
    await ChangeOrganisationType({
      params: Promise.resolve({ id }),
    }),
  )
}

beforeEach(() => {
  vi.clearAllMocks()

  vi.mocked(getOrganisationRegistration).mockResolvedValue({
    data: registration,
    error: undefined,
    response: { status: 200 },
  } as never)
})

describe('ChangeOrganisationType', () => {
  it('shows the heading and introduction', async () => {
    await renderPage()

    expect(
      screen.getByRole('heading', {
        name: 'Change organisation type request',
      }),
    ).toBeVisible()

    expect(
      screen.getByText(
        /Example Organisation have registered as a Treatment medicines organisation/i,
      ),
    ).toBeVisible()

    expect(
      screen.getByText(
        /By changing the organisation type this will resubmit the registration to the relevant approval body/,
      ),
    ).toBeVisible()
  })

  it('retrieves the registration using the registration ID', async () => {
    await renderPage('123')

    expect(getOrganisationRegistration).toHaveBeenCalledWith({
      client: {},
      path: { id: 123 },
    })
  })

  it('shows only the organisation types available to change to', async () => {
    await renderPage()

    expect(
      screen.getByRole('radio', {
        name: 'Preventative vaccines organisation',
      }),
    ).toBeVisible()

    expect(
      screen.getByRole('radio', {
        name: 'Treatment medicines and preventative vaccines organisation',
      }),
    ).toBeVisible()

    expect(
      screen.queryByRole('radio', {
        name: 'Treatment medicines organisation',
      }),
    ).not.toBeInTheDocument()

    expect(
      screen.queryByRole('radio', {
        name: 'Horizon scanning organisation',
      }),
    ).not.toBeInTheDocument()

    expect(
      screen.queryByRole('radio', {
        name: 'Strategic reporting organisation',
      }),
    ).not.toBeInTheDocument()

    expect(screen.getAllByRole('radio')).toHaveLength(2)
  })

  it('does not select an organisation type by default', async () => {
    await renderPage()

    screen.getAllByRole('radio').forEach((radio) => {
      expect(radio).not.toBeChecked()
    })
  })

  it('shows the Continue button', async () => {
    await renderPage()

    expect(screen.getByRole('button', { name: 'Continue' })).toBeVisible()
  })

  it('does not show any radio options when no scope changes are available', async () => {
    vi.mocked(getOrganisationRegistration).mockResolvedValue({
      data: {
        ...registration,
        permittedActions: [],
        scopeChangeOptions: [],
      },
      error: undefined,
      response: { status: 200 },
    } as never)

    await renderPage()

    expect(screen.queryAllByRole('radio')).toHaveLength(0)

    expect(screen.queryByRole('button', { name: 'Continue' })).not.toBeInTheDocument()

    expect(
      screen.getByText('No organisation type changes are available for this registration.'),
    ).toBeVisible()
  })

  it('returns not found when the registration ID is invalid', async () => {
    await expect(renderPage('invalid')).rejects.toThrow()

    expect(getOrganisationRegistration).not.toHaveBeenCalled()
  })

  it('returns not found when the registration does not exist', async () => {
    vi.mocked(getOrganisationRegistration).mockResolvedValue({
      data: undefined,
      error: {},
      response: { status: 404 },
    } as never)

    await expect(renderPage()).rejects.toThrow()
  })

  it('shows an error when the registration cannot be retrieved', async () => {
    vi.mocked(getOrganisationRegistration).mockResolvedValue({
      data: undefined,
      error: {},
      response: { status: 500 },
    } as never)

    await renderPage()

    expect(
      screen.getByRole('heading', {
        name: 'Change organisation type request',
      }),
    ).toBeVisible()

    expect(screen.getByRole('alert')).toHaveTextContent(
      'There was a problem retrieving the registration request. Please try again later.',
    )

    expect(screen.queryAllByRole('radio')).toHaveLength(0)

    expect(screen.queryByRole('button', { name: 'Continue' })).not.toBeInTheDocument()
  })
})
