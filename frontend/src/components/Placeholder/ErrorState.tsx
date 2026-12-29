import styles from './ErrorState.module.scss'

export const ErrorState = (props: React.PropsWithChildren) => {
  const { children, ...otherProps } = props
  return (
    <div role="alert" className={styles.error} {...otherProps}>
      <span className="visually-hidden">Error:</span> {children}
    </div>
  )
}
