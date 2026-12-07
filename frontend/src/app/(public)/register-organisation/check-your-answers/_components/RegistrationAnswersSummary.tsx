'use client'

import { useRouter } from 'next/navigation'

import { Button } from '@/components/Button/Button'
import {
  SummaryList,
  SummaryListAction,
  SummaryListRow,
} from '@/components/SummaryList/SummaryList'

import {
  organisationTypes,
  useRegistrationAnswers,
  type RegistrationAnswers,
} from '../../_lib/registrationAnswers'
import {
  changeAnswerHref,
  registrationPaths,
  registrationSubmittedHref,
} from '../../_lib/registrationLinks'

import type { SubmitEvent } from 'react'

type AnswerRow = {
  label: string
  value: string | undefined
  /** The page the answer is given on. */
  path: string
  /** Read after "Change" by assistive technology, so each link is unique on the page. */
  changeText: string
}

const answerSections = (answers: RegistrationAnswers): { title: string; rows: AnswerRow[] }[] => [
  {
    title: 'Organisation details',
    rows: [
      {
        label: 'Organisation type',
        value: organisationTypes.find((type) => type.value === answers.organisationType)?.label,
        path: registrationPaths.organisationType,
        changeText: 'organisation type',
      },
      {
        label: 'Organisation name',
        value: answers.organisationName,
        path: registrationPaths.organisationName,
        changeText: 'organisation name',
      },
      {
        label: 'Head office address',
        value: answers.headOfficeAddress,
        path: registrationPaths.headOfficeAddress,
        changeText: 'head office address',
      },
      {
        label: 'Head office email address',
        value: answers.headOfficeEmail,
        path: registrationPaths.headOfficeContactDetails,
        changeText: 'head office email address',
      },
      {
        label: 'Head office phone number',
        value: answers.headOfficePhone,
        path: registrationPaths.headOfficeContactDetails,
        changeText: 'head office phone number',
      },
    ],
  },
  {
    title: 'Signing authority details',
    rows: [
      {
        label: 'Full name',
        value: answers.signingAuthorityName,
        path: registrationPaths.signingAuthority,
        changeText: 'signing authority full name',
      },
      {
        label: 'Role',
        value: answers.signingAuthorityRole,
        path: registrationPaths.signingAuthority,
        changeText: 'signing authority role',
      },
      {
        label: 'Email address',
        value: answers.signingAuthorityEmail,
        path: registrationPaths.signingAuthority,
        changeText: 'signing authority email address',
      },
    ],
  },
  {
    title: 'Your details',
    rows: [
      {
        label: 'Full name',
        value: answers.championFullName,
        path: registrationPaths.yourDetails,
        changeText: 'your full name',
      },
      {
        label: 'Email address',
        value: answers.championEmail,
        path: registrationPaths.yourDetails,
        changeText: 'your email address',
      },
      {
        label: 'Phone number',
        value: answers.championPhone,
        path: registrationPaths.yourDetails,
        changeText: 'your phone number',
      },
    ],
  },
]

export function RegistrationAnswersSummary() {
  const router = useRouter()
  const answers = useRegistrationAnswers()

  if (!answers) {
    return null
  }

  const handleSubmit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    // TODO: send the application once the backend has a public organisation registration endpoint,
    // continue only on success, and clear the saved answers then.
    router.push(registrationSubmittedHref)
  }

  return (
    <>
      {answerSections(answers).map((section) => (
        <section key={section.title}>
          <h2>{section.title}</h2>
          <SummaryList>
            {section.rows.map((row) => (
              <SummaryListRow
                key={row.changeText}
                label={row.label}
                value={row.value || 'Not yet provided'}
              >
                <SummaryListAction
                  href={changeAnswerHref(row.path)}
                  visuallyHiddenText={row.changeText}
                >
                  Change
                </SummaryListAction>
              </SummaryListRow>
            ))}
          </SummaryList>
        </section>
      ))}

      <form method="post" noValidate onSubmit={handleSubmit}>
        <p>
          By submitting this application you are confirming that, to the best of your knowledge, the
          details you are providing are correct.
        </p>
        <Button type="submit" variant="cta">
          Agree and send
        </Button>
      </form>
    </>
  )
}
