import clsx from 'clsx'
import Image from 'next/image'

import styles from './Footer.module.scss'
import { Legal } from './Legal/Legal'
import { partnerLogos, partnerRowWidth, providerLogo } from './partnerLogos'

import type { CSSProperties } from 'react'

export type FooterProps = {
  // The partner logos are for the public site; signed-in portal pages show only the legal links.
  showLogos?: boolean
}

export function Footer({ showLogos = true }: FooterProps) {
  return (
    <footer className={styles.footer} data-component="footer">
      {showLogos && (
        <div className={styles.container}>
          <section className={styles.provider} aria-labelledby="footer-provided-by">
            <h2 className={styles.heading} id="footer-provided-by">
              Provided by
            </h2>
            <Image
              {...providerLogo}
              alt={providerLogo.alt}
              className={clsx(styles.logo, styles.providerLogo)}
            />
          </section>
          <section className={styles.partners} aria-labelledby="footer-partners">
            <h2 className={styles.heading} id="footer-partners">
              In association with
            </h2>
            <ul
              className={styles.logoList}
              style={
                {
                  '--logo-row-width': partnerRowWidth,
                  '--logo-count': partnerLogos.length,
                } as CSSProperties
              }
            >
              {partnerLogos.map(({ maxHeight, alt, ...logo }) => (
                <li key={logo.src}>
                  <Image
                    {...logo}
                    alt={alt}
                    className={clsx(styles.logo, styles.partnerLogo)}
                    style={{ '--logo-max-height': maxHeight } as CSSProperties}
                  />
                </li>
              ))}
            </ul>
          </section>
        </div>
      )}
      <Legal />
    </footer>
  )
}
