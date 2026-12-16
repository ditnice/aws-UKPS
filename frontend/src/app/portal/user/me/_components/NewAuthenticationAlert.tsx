import { Alert } from '@/components/Alert/Alert'

export const NewAuthenticationAlert = () => {
  return (
    <Alert type="caution">
      <h3>This will replace how you get your sign-in codes</h3>
      <p>
        Once you finish setting up your new method, you will no longer be able to use your current
        one to sign in. Your current method will keep working until then.
      </p>
    </Alert>
  )
}
