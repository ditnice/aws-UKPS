import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { registerOrganisation } from '@/client/generated'
import { errorMessages } from '@/lib/form/errorMessages'
import { router } from '@/test-utils/nextNavigation'

import {
  registrationAnswersStorageKey,
  type RegistrationAnswers,
} from '../../_lib/registrationAnswers'

import { RegistrationAnswersSummary } from './RegistrationAnswersSummary'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('@/client/generated', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/client/generated')>()),
  registerOrganisation: vi.fn(),
}))

const respondWith = (status: number) =>
  vi.mocked(registerOrganisation).mockResolvedValue({
    response: new Response(null, { status }),
  } as Awaited<ReturnType<typeof registerOrganisation>>)

beforeEach(() => {
  respondWith(204)
})

afterEach(() => {
  sessionStorage.clear()
})

const answers: RegistrationAnswers = {
  organisationType: 'HorizonScanning',
  organisationName: 'Acme Ltd',
  headOfficeAddress: '1 High Street\nLondon\nSW1A 1AA',
  headOfficeEmail: 'office@example.com',
  headOfficePhone: '01632 960 001',
  signingAuthorityName: 'Jane Smith',
  signingAuthorityRole: 'Director',
  signingAuthorityEmail: 'jane.smith@example.com',
  championFullName: 'Jo Bloggs',
  championEmail: 'jo.bloggs@example.com',
  championPhone: '07845 796 824',
}

const renderWith = (saved: RegistrationAnswers) => {
  sessionStorage.setItem(registrationAnswersStorageKey, JSON.stringify(saved))
  render(<RegistrationAnswersSummary />)
}

const getSection = (title: string) =>
  screen.getByRole('heading', { level: 2, name: title }).closest('section') as HTMLElement

const rowsOf = (section: HTMLElement) =>
  within(section)
    .getAllByRole('term')
    .map((term) => [term.textContent, term.nextElementSibling?.textContent])

describe('RegistrationAnswersSummary', () => {
  it('shows each section with its answers', () => {
    renderWith(answers)

    expect(rowsOf(getSection('Organisation details'))).toEqual([
      ['Organisation type', 'Horizon scanning organisation'],
      ['Organisation name', 'Acme Ltd'],
      ['Head office address', '1 High Street\nLondon\nSW1A 1AA'],
      ['Head office email address', 'office@example.com'],
      ['Head office phone number', '01632 960 001'],
    ])
    expect(rowsOf(getSection('Signing authority details'))).toEqual([
      ['Full name', 'Jane Smith'],
      ['Role', 'Director'],
      ['Email address', 'jane.smith@example.com'],
    ])
    expect(rowsOf(getSection('Your details'))).toEqual([
      ['Full name', 'Jo Bloggs'],
      ['Email address', 'jo.bloggs@example.com'],
      ['Phone number', '07845 796 824'],
    ])
  })

  it.each([
    ['organisation type', '/register/organisation/organisation-type'],
    ['organisation name', '/register/organisation/organisation-name'],
    ['head office address', '/register/organisation/head-office-address'],
    [
      'head office email address',
      '/register/organisation/head-office-contact-details',
      '#headOfficeEmail',
    ],
    [
      'head office phone number',
      '/register/organisation/head-office-contact-details',
      '#headOfficePhone',
    ],
    [
      'signing authority full name',
      '/register/organisation/signing-authority',
      '#signingAuthorityName',
    ],
    ['signing authority role', '/register/organisation/signing-authority', '#signingAuthorityRole'],
    [
      'signing authority email address',
      '/register/organisation/signing-authority',
      '#signingAuthorityEmail',
    ],
    ['your full name', '/register/organisation/your-details', '#championFullName'],
    ['your email address', '/register/organisation/your-details', '#championEmail'],
    ['your phone number', '/register/organisation/your-details', '#championPhone'],
  ])('links to change the %s and come back', (changeText, path, fragment = '') => {
    renderWith(answers)

    expect(screen.getByRole('link', { name: `Change ${changeText}` })).toHaveAttribute(
      'href',
      `${path}?returnTo=check-your-answers${fragment}`,
    )
  })

  it('gives every Change link its own destination', () => {
    renderWith(answers)

    const hrefs = screen
      .getAllByRole('link', { name: /^Change / })
      .map((link) => link.getAttribute('href'))
    expect(new Set(hrefs).size).toBe(hrefs.length)
  })

  it('shows answers not yet given', () => {
    renderWith({ organisationName: 'Acme Ltd' })

    const organisationRows = rowsOf(getSection('Organisation details'))
    expect(organisationRows[0]).toEqual(['Organisation type', 'Not yet provided'])
    expect(organisationRows[1]).toEqual(['Organisation name', 'Acme Ltd'])
    expect(rowsOf(getSection('Your details'))).toEqual([
      ['Full name', 'Not yet provided'],
      ['Email address', 'Not yet provided'],
      ['Phone number', 'Not yet provided'],
    ])
  })

  it('asks the user to agree before sending', () => {
    renderWith(answers)

    expect(
      screen.getByText(
        'By submitting this application you are confirming that, to the best of your knowledge, the details you are providing are correct.',
      ),
    ).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Agree and send' })).toBeInTheDocument()
  })

  const agreeAndSend = () =>
    userEvent.setup().click(screen.getByRole('button', { name: 'Agree and send' }))

  const problemLinks = () =>
    within(screen.getByRole('heading', { level: 3, name: 'There is a problem' }).parentElement!)
      .queryAllByRole('link')
      .map((link) => [link.textContent, link.getAttribute('href')])

  it('sends the answers, forgets them and continues to the submitted page', async () => {
    renderWith(answers)

    await agreeAndSend()

    expect(registerOrganisation).toHaveBeenCalledWith({
      body: {
        organisationType: 'HorizonScanning',
        organisationName: 'Acme Ltd',
        headOfficeAddress: '1 High Street\nLondon\nSW1A 1AA',
        headOfficeEmail: 'office@example.com',
        headOfficeTelephone: '01632 960 001',
        signingAuthorityName: 'Jane Smith',
        signingAuthorityRole: 'Director',
        signingAuthorityEmail: 'jane.smith@example.com',
        championFullName: 'Jo Bloggs',
        championEmail: 'jo.bloggs@example.com',
        championTelephone: '07845 796 824',
      },
    })
    expect(router.push).toHaveBeenCalledWith(
      '/register/organisation/registration-submitted?action=submitted',
    )
    expect(sessionStorage.getItem(registrationAnswersStorageKey)).toBeNull()
    expect(rowsOf(getSection('Your details'))).toEqual([
      ['Full name', 'Jo Bloggs'],
      ['Email address', 'jo.bloggs@example.com'],
      ['Phone number', '07845 796 824'],
    ])
  })

  it('lists missing answers instead of sending', async () => {
    const { championEmail: _champion, headOfficePhone: _phone, ...partial } = answers
    renderWith(partial)

    await agreeAndSend()

    expect(problemLinks()).toEqual([
      [
        'Enter the head office phone number',
        '/register/organisation/head-office-contact-details?returnTo=check-your-answers#headOfficePhone',
      ],
      [
        'Enter your email address',
        '/register/organisation/your-details?returnTo=check-your-answers#championEmail',
      ],
    ])
    expect(registerOrganisation).not.toHaveBeenCalled()
    expect(router.push).not.toHaveBeenCalled()
  })

  it('links to change the name when the organisation is already registered', async () => {
    respondWith(409)
    renderWith(answers)

    await agreeAndSend()

    expect(problemLinks()).toEqual([
      [
        errorMessages.organisationAlreadyRegistered,
        '/register/organisation/organisation-name?returnTo=check-your-answers',
      ],
    ])
    expect(router.push).not.toHaveBeenCalled()
    expect(sessionStorage.getItem(registrationAnswersStorageKey)).not.toBeNull()
  })

  it('asks the user to try again when sending fails', async () => {
    vi.mocked(registerOrganisation).mockRejectedValue(new Error('Network error'))
    renderWith(answers)

    await agreeAndSend()

    expect(screen.getByText(errorMessages.genericWithRetry)).toBeInTheDocument()
    expect(problemLinks()).toEqual([])
    expect(router.push).not.toHaveBeenCalled()
    expect(screen.getByRole('button', { name: 'Agree and send' })).toBeEnabled()
  })
})
