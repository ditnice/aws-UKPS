import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { router } from '@/test-utils/nextNavigation'

import { registrationAnswersStorageKey } from '../../_lib/registrationAnswers'

import { OrganisationTypeForm } from './OrganisationTypeForm'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

const continueHref = '/register-organisation/organisation-name'

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
})

afterEach(() => {
  sessionStorage.clear()
})

const savedAnswers = () => JSON.parse(sessionStorage.getItem(registrationAnswersStorageKey) ?? '{}')

describe('OrganisationTypeForm', () => {
  it('offers the five organisation types, none selected', () => {
    render(<OrganisationTypeForm continueHref={continueHref} />)

    expect(
      screen.getByRole('group', { name: 'What type of organisation are you registering?' }),
    ).toHaveAccessibleDescription('Select the option that best describes your organisation.')
    expect(
      screen.getAllByRole<HTMLInputElement>('radio').map((radio) => radio.labels?.[0]?.textContent),
    ).toEqual([
      'Treatment medicines organisation',
      'Preventative vaccines organisation',
      'Treatment medicines and preventative vaccines organisation',
      'Horizon scanning organisation',
      'Strategic reporting organisation',
    ])
    for (const radio of screen.getAllByRole('radio')) {
      expect(radio).not.toBeChecked()
    }
  })

  it('shows an error when continuing without a selection', async () => {
    render(<OrganisationTypeForm continueHref={continueHref} />)

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(screen.getByText('Select an option')).toBeInTheDocument()
    expect(router.push).not.toHaveBeenCalled()
  })

  it('clears the error once an option is selected', async () => {
    render(<OrganisationTypeForm continueHref={continueHref} />)

    await user.click(screen.getByRole('button', { name: 'Continue' }))
    await user.click(screen.getByRole('radio', { name: 'Horizon scanning organisation' }))

    expect(screen.queryByText('Select an option')).not.toBeInTheDocument()
  })

  it('continues to the next page once an option is selected', async () => {
    render(<OrganisationTypeForm continueHref={continueHref} />)

    await user.click(screen.getByRole('radio', { name: 'Strategic reporting organisation' }))
    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(router.push).toHaveBeenCalledWith('/register-organisation/organisation-name')
    expect(savedAnswers()).toEqual({ organisationType: 'strategic-reporting' })
  })

  it('shows the saved answer and keeps other answers when it changes', async () => {
    sessionStorage.setItem(
      registrationAnswersStorageKey,
      JSON.stringify({ organisationType: 'horizon-scanning', organisationName: 'Acme Ltd' }),
    )
    render(<OrganisationTypeForm continueHref={continueHref} />)

    expect(screen.getByRole('radio', { name: 'Horizon scanning organisation' })).toBeChecked()

    await user.click(screen.getByRole('radio', { name: 'Preventative vaccines organisation' }))
    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(savedAnswers()).toEqual({
      organisationType: 'preventative-vaccines',
      organisationName: 'Acme Ltd',
    })
  })
})
