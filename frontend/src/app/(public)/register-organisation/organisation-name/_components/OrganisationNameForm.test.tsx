import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { getOrganisationsPublicOptions } from '@/client/generated'
import { errorMessages } from '@/lib/form/errorMessages'
import { router } from '@/test-utils/nextNavigation'

import { registrationAnswersStorageKey } from '../../_lib/registrationAnswers'

import { OrganisationNameForm } from './OrganisationNameForm'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

const continueHref = '/register-organisation/head-office-address'

vi.mock('@/client/generated', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/client/generated')>()),
  getOrganisationsPublicOptions: vi.fn(),
}))

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
  vi.mocked(getOrganisationsPublicOptions).mockResolvedValue({
    data: [{ id: 1, organisationName: 'Acme Pharma Ltd' }],
    error: undefined,
  } as Awaited<ReturnType<typeof getOrganisationsPublicOptions>>)
})

afterEach(() => {
  sessionStorage.clear()
})

const savedAnswers = () => JSON.parse(sessionStorage.getItem(registrationAnswersStorageKey) ?? '{}')

const getNameInput = () =>
  screen.getByRole('textbox', { name: 'What is the name of your organisation?' })

const continueWith = async (name: string) => {
  if (name) await user.type(getNameInput(), name)
  await user.click(screen.getByRole('button', { name: 'Continue' }))
}

describe('OrganisationNameForm', () => {
  it('labels the empty text box with the question', () => {
    render(<OrganisationNameForm continueHref={continueHref} />)

    expect(getNameInput()).toHaveValue('')
  })

  it.each(['', '   '])('shows an error when continuing with %j', async (name) => {
    render(<OrganisationNameForm continueHref={continueHref} />)

    await continueWith(name)

    expect(screen.getByText(errorMessages.registeringOrganisationNameRequired)).toBeInTheDocument()
    expect(getNameInput()).toBeInvalid()
    expect(getOrganisationsPublicOptions).not.toHaveBeenCalled()
    expect(router.push).not.toHaveBeenCalled()
  })

  it('does not save a name that is already registered', async () => {
    render(<OrganisationNameForm continueHref={continueHref} />)

    await continueWith('Acme Pharma Ltd')

    expect(await screen.findByText(errorMessages.organisationAlreadyRegistered)).toBeInTheDocument()
    expect(sessionStorage.getItem(registrationAnswersStorageKey)).toBeNull()
  })

  it('shows an error when the organisation is already registered, ignoring case and spaces', async () => {
    render(<OrganisationNameForm continueHref={continueHref} />)

    await continueWith('  acme PHARMA ltd ')

    expect(await screen.findByText(errorMessages.organisationAlreadyRegistered)).toBeInTheDocument()
    expect(router.push).not.toHaveBeenCalled()
  })

  it('rechecks the name when the user leaves the field after a failed continue', async () => {
    render(<OrganisationNameForm continueHref={continueHref} />)

    await continueWith('')
    await user.type(getNameInput(), 'Acme Vaccines Ltd')

    expect(screen.getByText(errorMessages.registeringOrganisationNameRequired)).toBeInTheDocument()

    await user.tab()

    expect(
      screen.queryByText(errorMessages.registeringOrganisationNameRequired),
    ).not.toBeInTheDocument()
  })

  it('clears the already registered error once the name is changed', async () => {
    render(<OrganisationNameForm continueHref={continueHref} />)

    await continueWith('Acme Pharma Ltd')
    expect(await screen.findByText(errorMessages.organisationAlreadyRegistered)).toBeInTheDocument()

    await user.type(getNameInput(), ' Vaccines')

    expect(screen.queryByText(errorMessages.organisationAlreadyRegistered)).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(router.push).toHaveBeenCalledWith('/register-organisation/head-office-address')
  })

  it('continues to the next page for a new organisation', async () => {
    render(<OrganisationNameForm continueHref={continueHref} />)

    await continueWith(' Acme Vaccines Ltd ')

    expect(router.push).toHaveBeenCalledWith('/register-organisation/head-office-address')
    expect(savedAnswers()).toEqual({ organisationName: 'Acme Vaccines Ltd' })
  })

  it('shows the saved answer', () => {
    sessionStorage.setItem(
      registrationAnswersStorageKey,
      JSON.stringify({ organisationName: 'Acme Vaccines Ltd' }),
    )
    render(<OrganisationNameForm continueHref={continueHref} />)

    expect(getNameInput()).toHaveValue('Acme Vaccines Ltd')
  })

  it('continues when the registered organisations cannot be fetched', async () => {
    vi.mocked(getOrganisationsPublicOptions).mockRejectedValue(new Error('Network error'))
    render(<OrganisationNameForm continueHref={continueHref} />)

    await continueWith('Acme Pharma Ltd')

    expect(router.push).toHaveBeenCalledWith('/register-organisation/head-office-address')
  })
})
