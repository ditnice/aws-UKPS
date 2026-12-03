import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { router } from '@/test-utils/nextNavigation'

import {
  registrationAnswersStorageKey,
  type RegistrationAnswers,
} from '../../_lib/registrationAnswers'

import { RegistrationAnswersSummary } from './RegistrationAnswersSummary'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

afterEach(() => {
  sessionStorage.clear()
})

const answers: RegistrationAnswers = {
  organisationType: 'horizon-scanning',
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
    ['organisation type', '/register-organisation/organisation-type'],
    ['organisation name', '/register-organisation/organisation-name'],
    ['head office address', '/register-organisation/head-office-address'],
    ['head office email address', '/register-organisation/head-office-contact-details'],
    ['head office phone number', '/register-organisation/head-office-contact-details'],
    ['signing authority full name', '/register-organisation/signing-authority'],
    ['signing authority role', '/register-organisation/signing-authority'],
    ['signing authority email address', '/register-organisation/signing-authority'],
    ['your full name', '/register-organisation/your-details'],
    ['your email address', '/register-organisation/your-details'],
    ['your phone number', '/register-organisation/your-details'],
  ])('links to change the %s and come back', (changeText, path) => {
    renderWith(answers)

    expect(screen.getByRole('link', { name: `Change ${changeText}` })).toHaveAttribute(
      'href',
      `${path}?returnTo=check-your-answers`,
    )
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

  it('continues to the registration submitted page on agree and send', async () => {
    renderWith(answers)

    await userEvent.setup().click(screen.getByRole('button', { name: 'Agree and send' }))

    expect(router.push).toHaveBeenCalledWith(
      '/register-organisation/registration-submitted?action=submitted',
    )
  })
})
