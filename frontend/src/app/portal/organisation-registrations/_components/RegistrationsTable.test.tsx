import { render, screen, within } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'

import type { OrganisationRegistrationListItemDto } from '@/client/generated'

import RegistrationsTable from './RegistrationsTable'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

const registration: OrganisationRegistrationListItemDto = {
  id: 7,
  championFullName: 'Jo Bloggs',
  championEmail: 'jo.bloggs@acme.example',
  organisationName: 'Acme Pharma',
  scope: 'TreatmentMedicinesAndPreventativeVaccines',
  status: 'AwaitingSetup',
  submittedAt: '2027-01-20T12:00:00Z',
  canManage: true,
}

const renderTable = (item: Partial<OrganisationRegistrationListItemDto> = {}) =>
  render(
    <RegistrationsTable
      data={{ items: [{ ...registration, ...item }], totalCount: 1, page: 1, pageSize: 10 }}
      query={{ page: 1, pageSize: 10 }}
    />,
  )

describe('RegistrationsTable', () => {
  it('shows the columns in order', () => {
    renderTable()

    expect(screen.getAllByRole('columnheader').map((header) => header.textContent)).toEqual([
      expect.stringContaining('Email address'),
      expect.stringContaining('Champion user name'),
      expect.stringContaining('Organisation'),
      expect.stringContaining('Organisation type'),
      expect.stringContaining('Registration requested'),
      expect.stringContaining('Registration status'),
      'Action',
    ])
  })

  it('shows the request with its type and status labels', () => {
    renderTable()

    const cells = within(screen.getAllByRole('row')[1]).getAllByRole('cell')
    expect(cells.map((cell) => cell.textContent)).toEqual([
      'jo.bloggs@acme.example',
      'Jo Bloggs',
      'Acme Pharma',
      'Treatment medicines and preventative vaccines',
      '20/01/2027',
      'Signed, awaiting setup',
      'Manage Acme Pharma',
    ])
  })

  it('shows newest first as the active sort by default', () => {
    render(
      <RegistrationsTable
        data={{ items: [registration], totalCount: 1, page: 1, pageSize: 10 }}
        query={{ page: 1, pageSize: 10, sortBy: 'SubmittedAt', sortDirection: 'Descending' }}
      />,
    )

    expect(screen.getByRole('columnheader', { name: /Registration requested/ })).toHaveAttribute(
      'aria-sort',
      'descending',
    )
  })

  it('links to the request when the body can manage it', () => {
    renderTable()

    expect(screen.getByRole('link', { name: /^Manage\s*Acme Pharma$/ })).toHaveAttribute(
      'href',
      '/portal/organisation-registrations/7',
    )
  })

  it('shows not applicable when the body cannot manage the request', () => {
    renderTable({ canManage: false })

    expect(screen.queryByRole('link', { name: /Manage/ })).not.toBeInTheDocument()
    expect(screen.getByRole('cell', { name: 'Not applicable' })).toBeInTheDocument()
  })

  it('says when there are no requests', () => {
    render(
      <RegistrationsTable
        data={{ items: [], totalCount: 0, page: 1, pageSize: 10 }}
        query={{ page: 1, pageSize: 10 }}
      />,
    )

    expect(screen.getByRole('cell', { name: 'No registration requests found' })).toBeVisible()
  })
})
