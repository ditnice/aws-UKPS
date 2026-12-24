'use client'

import { useRouter } from 'next/navigation'
import { useEffect, useRef, useState } from 'react'

import { registerOrganisation, type RegisterOrganisationCommandDto } from '@/client/generated'
import { Alert } from '@/components/Alert/Alert'
import { BackLink } from '@/components/BackLink/BackLink'
import { Button } from '@/components/Button/Button'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import {
  SummaryList,
  SummaryListAction,
  SummaryListRow,
} from '@/components/SummaryList/SummaryList'
import { errorMessages } from '@/lib/form/errorMessages'

import {
  clearRegistrationAnswers,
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
  /** The answer's field, when its page asks more than one question. */
  fieldId?: string
  /** Read after "Change" by assistive technology, so each link is unique on the page. */
  changeText: string
  /**
   * Shown in the problem list when the answer has not been given. The page's own error where it
   * names the answer; generic ones like "Enter an email address" would be ambiguous here.
   */
  missingMessage: string
}

type Problem = { message: string; href?: string }

const answerSections = (answers: RegistrationAnswers): { title: string; rows: AnswerRow[] }[] => [
  {
    title: 'Organisation details',
    rows: [
      {
        label: 'Organisation type',
        value: organisationTypes.find((type) => type.value === answers.organisationType)?.label,
        path: registrationPaths.organisationType,
        changeText: 'organisation type',
        missingMessage: 'Select the type of organisation',
      },
      {
        label: 'Organisation name',
        value: answers.organisationName,
        path: registrationPaths.organisationName,
        changeText: 'organisation name',
        missingMessage: errorMessages.registeringOrganisationNameRequired,
      },
      {
        label: 'Head office address',
        value: answers.headOfficeAddress,
        path: registrationPaths.headOfficeAddress,
        changeText: 'head office address',
        missingMessage: errorMessages.headOfficeAddressRequired,
      },
      {
        label: 'Head office email address',
        value: answers.headOfficeEmail,
        path: registrationPaths.headOfficeContactDetails,
        fieldId: 'headOfficeEmail',
        changeText: 'head office email address',
        missingMessage: 'Enter the head office email address',
      },
      {
        label: 'Head office phone number',
        value: answers.headOfficePhone,
        path: registrationPaths.headOfficeContactDetails,
        fieldId: 'headOfficePhone',
        changeText: 'head office phone number',
        missingMessage: 'Enter the head office phone number',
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
        fieldId: 'signingAuthorityName',
        changeText: 'signing authority full name',
        missingMessage: errorMessages.signingAuthorityNameRequired,
      },
      {
        label: 'Role',
        value: answers.signingAuthorityRole,
        path: registrationPaths.signingAuthority,
        fieldId: 'signingAuthorityRole',
        changeText: 'signing authority role',
        missingMessage: errorMessages.signingAuthorityRoleRequired,
      },
      {
        label: 'Email address',
        value: answers.signingAuthorityEmail,
        path: registrationPaths.signingAuthority,
        fieldId: 'signingAuthorityEmail',
        changeText: 'signing authority email address',
        missingMessage: 'Enter the email address of the signing authority',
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
        fieldId: 'championFullName',
        changeText: 'your full name',
        missingMessage: errorMessages.personalFullNameRequired,
      },
      {
        label: 'Email address',
        value: answers.championEmail,
        path: registrationPaths.yourDetails,
        fieldId: 'championEmail',
        changeText: 'your email address',
        missingMessage: errorMessages.personalEmailRequired,
      },
      {
        label: 'Phone number',
        value: answers.championPhone,
        path: registrationPaths.yourDetails,
        fieldId: 'championPhone',
        changeText: 'your phone number',
        missingMessage: errorMessages.personalPhoneRequired,
      },
    ],
  },
]

/** The request body, or `undefined` while any answer is missing. */
function toRegisterCommand(
  answers: RegistrationAnswers,
): RegisterOrganisationCommandDto | undefined {
  const {
    organisationType,
    organisationName,
    headOfficeAddress,
    headOfficeEmail,
    headOfficePhone,
    signingAuthorityName,
    signingAuthorityRole,
    signingAuthorityEmail,
    championFullName,
    championEmail,
    championPhone,
  } = answers
  if (
    !organisationType ||
    !organisationName ||
    !headOfficeAddress ||
    !headOfficeEmail ||
    !headOfficePhone ||
    !signingAuthorityName ||
    !signingAuthorityRole ||
    !signingAuthorityEmail ||
    !championFullName ||
    !championEmail ||
    !championPhone
  ) {
    return undefined
  }
  return {
    organisationType,
    organisationName,
    headOfficeAddress,
    headOfficeEmail,
    headOfficeTelephone: headOfficePhone,
    signingAuthorityName,
    signingAuthorityRole,
    signingAuthorityEmail,
    championFullName,
    championEmail,
    championTelephone: championPhone,
  }
}

async function sendRegistration(
  command: RegisterOrganisationCommandDto,
): Promise<'sent' | 'nameTaken' | 'failed'> {
  try {
    const { response } = await registerOrganisation({ body: command })
    if (response?.ok) return 'sent'
    return response?.status === 409 ? 'nameTaken' : 'failed'
  } catch {
    return 'failed'
  }
}

export function RegistrationAnswersSummary() {
  const router = useRouter()
  const savedAnswers = useRegistrationAnswers()
  // Kept once sent, so clearing the saved answers does not empty the page before it moves on.
  const [sentAnswers, setSentAnswers] = useState<RegistrationAnswers>()
  const answers = sentAnswers ?? savedAnswers
  const [problems, setProblems] = useState<Problem[]>([])
  const [isSending, setIsSending] = useState(false)
  const problemsRef = useRef<HTMLDivElement>(null)

  // Move focus to the problems, so they are announced and in view after pressing the button.
  useEffect(() => {
    if (problems.length > 0) {
      problemsRef.current?.focus()
    }
  }, [problems])

  const header = (
    <PageHeader
      backLink={<BackLink href={registrationPaths.yourDetails}>Back</BackLink>}
      heading="Check your answers before sending your application"
    />
  )

  if (!answers) {
    return header
  }

  const sections = answerSections(answers)

  const handleSubmit = async (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    const command = toRegisterCommand(answers)
    if (!command) {
      setProblems(
        sections
          .flatMap((section) => section.rows)
          .filter((row) => !row.value)
          .map((row) => ({
            message: row.missingMessage,
            href: changeAnswerHref(row.path, row.fieldId),
          })),
      )
      return
    }

    setIsSending(true)
    const outcome = await sendRegistration(command)
    if (outcome === 'sent') {
      setSentAnswers(answers)
      clearRegistrationAnswers()
      router.push(registrationSubmittedHref)
      return
    }

    setIsSending(false)
    setProblems([
      outcome === 'nameTaken'
        ? {
            message: errorMessages.organisationAlreadyRegistered,
            href: changeAnswerHref(registrationPaths.organisationName),
          }
        : { message: errorMessages.genericWithRetry },
    ])
  }

  return (
    <>
      {problems.length > 0 && (
        <div ref={problemsRef} tabIndex={-1}>
          <Alert type="error">
            <h3>There is a problem</h3>
            {problems.some((problem) => problem.href) && (
              <p>Change the information before you send your application:</p>
            )}
            <ul>
              {problems.map((problem) => (
                <li key={problem.message}>
                  {problem.href ? <a href={problem.href}>{problem.message}</a> : problem.message}
                </li>
              ))}
            </ul>
          </Alert>
        </div>
      )}

      {header}

      {sections.map((section) => (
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
                  href={changeAnswerHref(row.path, row.fieldId)}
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
        <Button disabled={isSending} type="submit" variant="cta">
          Agree and send
        </Button>
      </form>
    </>
  )
}
