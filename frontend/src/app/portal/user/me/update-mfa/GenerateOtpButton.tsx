'use client'

import { useFormStatus } from 'react-dom'

import { Button } from '@/components/Button/Button'

const GenerateOtpButton = () => {
  const { pending } = useFormStatus()

  return (
    <Button buttonType="submit" variant="cta" disabled={pending}>
      Confirm
    </Button>
  )
}

export default GenerateOtpButton
