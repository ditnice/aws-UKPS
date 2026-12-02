import Link from 'next/link'

import { Button } from '@/components/Button/Button'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { registrationPaths } from './_lib/registrationLinks'

export default function OrganisationRegistrationInfo() {
  return (
    <>
      <PageHeader heading="Register your organisation for UK PharmaScan" />
      <p>
        Use this service to register your organisation to use UK PharmaScan. UK PharmaScan collects
        information about medicines in development so the NHS and other organisations can plan
        services and make informed decisions across the UK.
      </p>

      <h2>Who this service is for</h2>
      <p>You can register your organisation if it is either:</p>
      <ul>
        <li>a treatment medicines organisation, or</li>
        <li>a preventative vaccine organisation, or</li>
        <li>an approved horizon scanning organisation</li>
      </ul>
      <p>Your organisation cannot register if it is a consultancy.</p>
      <p>Horizon scanning organisations must be approved by NICE.</p>
      <p>Treatment medicines organisation registrations are reviewed by ABPI.</p>
      <p>Preventative vaccine organisations must be approved by JCVI.</p>

      <h2>How UK PharmaScan is used</h2>
      <p>
        Treatment medicine organisations use UK PharmaScan to enter information about medicines
        from:
      </p>
      <ul>
        <li>three years before UK availability, or</li>
        <li>the start of phase III clinical trials (whichever is earlier)</li>
      </ul>
      <p>
        NHS England, NHS Improvement and horizon scanning organisations use UK PharmaScan data to
        support:
      </p>
      <ul>
        <li>identification of transformative medicines for the Accelerated Access Collaborative</li>
        <li>development of Health Technology Appraisal (HTA) schedules by NICE, SMC and AWMSG</li>
        <li>production of briefings and resources for the NHS in England, Scotland and Wales</li>
        <li>local planning, including formulary development, service design and budgeting</li>
        <li>national planning and prioritising engagement with companies</li>
      </ul>

      <h2>Before you start</h2>
      <p>To complete this registration, you will need to provide:</p>
      <ul>
        <li>the name and contact details of your organisation</li>
        <li>the name and contact details of a signing authority</li>
      </ul>
      <p>
        You will need to nominate a signing authority to register your organisation for UK
        PharmaScan data sharing.
      </p>
      <p>
        A signing authority is someone in your organisation who has the authority to act on its
        behalf and sign the{' '}
        <a href="/documents/uk-pharmascan-user-agreement.pdf" download>
          user agreement
        </a>{' '}
        to consent to sharing data.
      </p>
      <p>
        You will automatically be assigned the champion user role for your company. This role can be
        transferred to another user after registration.
      </p>
      <p>The champion user:</p>
      <ul>
        <li>completes the registration on behalf of the organisation</li>
        <li>sets up and manages all UK PharmaScan users for the organisation</li>
        <li>creates, removes and updates user permissions</li>
      </ul>

      <h2>What happens after you submit the form</h2>
      <ol>
        <li>
          Your registration details are reviewed:
          <ul>
            <li>by ABPI for treatment medicine organisations</li>
            <li>by NICE for horizon scanning organisations</li>
            <li>by JCVI for preventative vaccine organisations</li>
          </ul>
        </li>
        <li>
          If your organisation meets the criteria:
          <ul>
            <li>
              the signing authority receives an email asking them to digitally sign the UK
              PharmaScan user agreement
            </li>
          </ul>
        </li>
        <li>
          Once the agreement is signed:
          <ul>
            <li>the champion user receives an email to set up their UK PharmaScan account</li>
          </ul>
        </li>
        <li>
          The champion user can then:
          <ul>
            <li>create and manage accounts for other users in the organisation</li>
          </ul>
        </li>
      </ol>
      <p>
        If your organisation does not meet the criteria, you will receive an email explaining why
        the registration was not approved.
      </p>

      <h2>How long it takes</h2>
      <p>Completing the registration form takes around 10 minutes.</p>
      <p>Reviews are completed once all required information has been provided.</p>
      <Button elementType={Link} href={registrationPaths.organisationType} variant="cta">
        Start now
      </Button>
    </>
  )
}
