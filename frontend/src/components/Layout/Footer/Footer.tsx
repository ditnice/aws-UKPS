import clsx from 'clsx'
import Image from 'next/image'

import styles from './Footer.module.scss'
import { Legal } from './Legal/Legal'
import { partnerLogos, providerLogo } from './partnerLogos'

export function Footer() {
  return (
    <footer className={styles.footer} data-component="footer">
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
          <ul className={styles.logoList}>
            {partnerLogos.map(({ size, alt, ...logo }) => (
              <li key={logo.src}>
                <Image {...logo} alt={alt} className={clsx(styles.logo, styles[size])} />
              </li>
            ))}
          </ul>
        </section>
      </div>
      <Legal />
    </footer>
  )
}
