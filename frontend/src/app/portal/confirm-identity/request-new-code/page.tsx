import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { getConfirmIdentityPageHref, type PageParams, parseTypedPageParams } from '../navigation'

import { RequestNewCodeForm } from './RequestNewCodeForm'

const ConfirmIdentityRequestNewCodePage = async (pageParams: PageParams) => {
  const { returnTo } = await parseTypedPageParams(pageParams)

  return (
    <>
      <PageHeader
        backLink={<BackLink href={getConfirmIdentityPageHref({ returnTo })} replace />}
        heading="Request a new security code"
      />
      <RequestNewCodeForm returnTo={returnTo} />
    </>
  )
}

export default ConfirmIdentityRequestNewCodePage
