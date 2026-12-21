import type { ReactNode } from 'react'

/**
 * How wide a page's content may grow, as a share of the viewport. The content is never narrower
 * than the standard page, so these only take effect on wide screens.
 */
export type PageWidthOption = 'two-thirds' | 'three-quarters' | 'full'

type PageWidthProps = {
  width: PageWidthOption
  children: ReactNode
}

/**
 * Widens a page past the standard maximum width, for content such as a wide table. The layout's
 * container reads the width (see ApplicationLayout.module.scss).
 *
 * Use it when a page needs its width whoever is viewing it. A width that depends on the user, such
 * as their organisation type, belongs in the portal layout's default instead. A PageWidth on the
 * page overrides that default.
 */
export const PageWidth = ({ width, children }: PageWidthProps) => (
  <div data-page-width={width}>{children}</div>
)
