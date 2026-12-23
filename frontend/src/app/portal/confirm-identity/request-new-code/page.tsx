import { BackLinkBrowser } from '@/components/BackLinkBrowser/BackLinkBrowser'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { type PageParams, parseTypedPageParams } from '../navigation'

import { RequestNewCodeForm } from './RequestNewCodeForm'

const ConfirmIdentityRequestNewCodePage = async (pageParams: PageParams) => {
  const { returnTo } = await parseTypedPageParams(pageParams)

  return (
    <>
      <PageHeader backLink={<BackLinkBrowser />} heading="Request a new security code" />
      <RequestNewCodeForm returnTo={returnTo} />
    </>
  )
}

export default ConfirmIdentityRequestNewCodePage
