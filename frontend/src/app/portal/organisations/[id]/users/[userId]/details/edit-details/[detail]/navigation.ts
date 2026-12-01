import { notFound } from 'next/navigation'

import {
  buildMyDetailsHref,
  SearchParams as MyDetailsSearchParams,
} from '@/app/portal/user/me/navigation'
import { parsePositiveInteger } from '@/lib/valueParsing'

import {
  buildViewUserDetailsHref,
  SearchParams as ViewUserDetailsSearchParams,
} from '../../navigation'

const userDetails = ['fullName', 'contactNumber', 'email'] as const
export type UserDetail = (typeof userDetails)[number]

export type PageProps = {
  params: Promise<{
    id: string
    userId: string
    detail: string
  }>
  searchParams?: Promise<{
    verificationLinkResent?: string
    error?: string
  }>
}

type CommonPageProps = {
  userId: number
  organisationId: number
}

export type TypedPageProps = (
  | {
      detail: Exclude<UserDetail, 'email'>
    }
  | {
      detail: 'email'
      verificationLinkResent?: true
      error?: true
    }
) &
  CommonPageProps

export type StaticPageProps = {
  userId: number
  organisationId: number
  detail: UserDetail
}

const isUserDetail = (value: string): value is UserDetail =>
  (userDetails as readonly string[]).includes(value)

const parseTrueFlag = (value: string | undefined): true | undefined =>
  value?.toLowerCase() === 'true' ? true : undefined

export const getStaticProps = ({
  detail,
  userId,
  organisationId,
}: TypedPageProps): StaticPageProps => {
  return { detail, userId, organisationId }
}

export const findTypedPageProps = async (props: PageProps): Promise<TypedPageProps> => {
  const params = await props.params
  const searchParams = await props.searchParams

  const detail = isUserDetail(params.detail) ? params.detail : notFound()

  const common: CommonPageProps = {
    organisationId: parsePositiveInteger(params.id) ?? notFound(),
    userId: parsePositiveInteger(params.userId) ?? notFound(),
  }

  if (detail === 'email') {
    return {
      ...common,
      detail,
      verificationLinkResent: parseTrueFlag(searchParams?.verificationLinkResent),
      error: parseTrueFlag(searchParams?.error),
    }
  }

  return { ...common, detail }
}

export const buildUpdateUserDetailsHref = (props: TypedPageProps): string => {
  const query = new URLSearchParams()

  if (props.detail === 'email') {
    if (props.verificationLinkResent) query.set('verificationLinkResent', 'true')
    if (props.error) query.set('error', 'true')
  }

  const path = `/portal/organisations/${props.organisationId}/users/${props.userId}/details/edit-details/${props.detail}`
  const qs = query.toString()
  return qs ? `${path}?${qs}` : path
}

export const buildReturnLink = ({
  organisationId,
  userId,
  viewingCurrentUser,
}: {
  organisationId: number
  userId: number
  viewingCurrentUser?: boolean
}): string =>
  viewingCurrentUser ? buildMyDetailsHref() : buildViewUserDetailsHref({ organisationId, userId })

type OnSuccessFlag = keyof MyDetailsSearchParams & keyof ViewUserDetailsSearchParams
const onSuccessFlags: Record<UserDetail, OnSuccessFlag> = {
  fullName: 'updated',
  contactNumber: 'updated',
  email: 'requestedNewEmail',
}

export const buildSuccessRedirect = (props: {
  organisationId: number
  userId: number
  detail: UserDetail
  viewingCurrentUser?: boolean
}): string => {
  const url = new URL(buildReturnLink(props), 'http://placeholder.local')
  url.searchParams.set(onSuccessFlags[props.detail], 'true')
  return url.pathname + url.search + url.hash
}
