import styles from './Legal.module.scss'

const legalLinks = [
  { href: 'https://www.nice.org.uk/terms-and-conditions', label: 'Terms and conditions' },
  { href: 'https://www.nice.org.uk/accessibility', label: 'Accessibility' },
  { href: 'https://www.nice.org.uk/get-involved/contact-us', label: 'Contact us' },
  { href: 'https://www.nice.org.uk/cookies', label: 'Cookies' },
]

export function Legal() {
  return (
    <div className={styles.wrapper}>
      <div className={styles.container}>
        <nav className={styles.menu} aria-label="Legal menu">
          <ul>
            {legalLinks.map(({ href, label }) => (
              <li key={href}>
                <a href={href}>{label}</a>
              </li>
            ))}
          </ul>
        </nav>
      </div>
    </div>
  )
}
