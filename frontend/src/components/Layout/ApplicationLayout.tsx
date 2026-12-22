'use client'

import { Container } from '@nice-digital/nds-container'

import styles from './ApplicationLayout.module.scss'
import { Footer } from './Footer/Footer'
import { Header } from './Header/Header'
import { NavLinkItem } from './Header/Nav/NavLinks/NavLinks'
import { Main } from './Main/Main'

import type { PageWidthOption } from './PageWidth/PageWidth'
import type { ReactElement, ReactNode } from 'react'

export function ApplicationLayout({
  links,
  headerExtension,
  showFooterLogos = true,
  pageWidth,
  children,
}: {
  links: NavLinkItem[]
  headerExtension?: ReactElement
  showFooterLogos?: boolean
  /**
   * The width every page gets by default, chosen from the user (see the portal layout). A page that
   * needs its own width whoever is viewing it uses PageWidth, which overrides this.
   */
  pageWidth?: PageWidthOption
  children: ReactNode
}) {
  return (
    <>
      <div className={styles.contentWrapper} data-page-width={pageWidth}>
        <Header skipLinkId="content-start" links={links} headerExtension={headerExtension} />
        <Main className={styles.mainContent} id="content-start">
          <Container className={styles.container}>{children}</Container>
        </Main>
        <Footer showLogos={showFooterLogos} />
      </div>
    </>
  )
}
