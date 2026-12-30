export type ChangeOrganisationTypeAction = 'pre-registration' | 'post-registration'

const isChangeOrganisationTypeAction = (value: unknown): value is ChangeOrganisationTypeAction =>
  value === 'pre-registration' || value === 'post-registration'

/** The action the registrations page was reached with after an organisation type change, or undefined for anything else. */
export const parseOrganisationChangeAction = (value: string | string[] | undefined) =>
  isChangeOrganisationTypeAction(value) ? value : undefined
