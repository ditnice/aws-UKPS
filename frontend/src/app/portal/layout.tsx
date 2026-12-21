import { OrganisationType } from '@/client/generated'
import { ApplicationLayout } from '@/components/Layout/ApplicationLayout'
import { OrganisationSwitcher } from '@/components/Layout/Header/OrganisationSwitcher/OrganisationSwitcher'
import { inter, lora } from '@/styles/fonts'
import '@/styles/global.scss'

import { getUserOrganisationContext } from './_lib/userOrganisationContext'
import { createLinks } from './linkCreation'

import type { ReactNode } from 'react'

// Links depend on the current user, so the whole portal must render per request.
export const dynamic = 'force-dynamic'

export const metadata = {
  description: 'An essential first step to market access for medicines.',
  title: 'UK PharmaScan Portal',
}

export default async function PortalLayout({ children }: { children: ReactNode }) {
  const me = await getUserOrganisationContext()
  const links = createLinks(me)
  const headerExtension = me?.hasMultipleOrganisations ? (
    <OrganisationSwitcher organisationName={me.organisationName} />
  ) : undefined
  // Horizon Scanning pages are wide, starting with the home page, so the rest follow. This is the
  // only place the width depends on who is signed in; a page that is always wide uses PageWidth.
  const pageWidth =
    me?.organisationType === OrganisationType.HORIZON_SCANNING ? 'three-quarters' : undefined

  return (
    <html className={`${inter.variable} ${lora.variable}`} lang="en">
      <body>
        <ApplicationLayout
          links={links}
          headerExtension={headerExtension}
          showFooterLogos={false}
          pageWidth={pageWidth}
        >
          {children}
        </ApplicationLayout>
      </body>
    </html>
  )
}
