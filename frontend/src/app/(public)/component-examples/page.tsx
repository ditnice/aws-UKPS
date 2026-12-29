import RenderPageLayout from '@/components/RenderPageLayout'

import { exampleBlocks } from './exampleBlocks'

export const metadata = {
  title: 'Component examples - UK PharmaScan',
  description: 'Every block editors can add to a page in Payload.',
  // Reference content for editors and developers, not for search results.
  robots: { index: false, follow: false },
}

export default function ComponentExamplesPage() {
  return (
    <RenderPageLayout
      blocks={exampleBlocks}
      pageHeader={{
        preheading: 'Payload',
        lead: metadata.description,
        description: 'This page header is also editable in Payload.',
      }}
      title="Component examples"
    />
  )
}
