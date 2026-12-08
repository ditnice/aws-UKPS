'use client'

import { useFormStatus } from 'react-dom'

import { Button } from '@/components/Button/Button'

const GenerateOtpButton = () => {
  const { pending } = useFormStatus()

  return (
    <Button buttonType="submit" variant="cta" disabled={pending}>
      Continue
    </Button>
  )
}

export default GenerateOtpButton
