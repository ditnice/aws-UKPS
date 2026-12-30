type InvalidLinkMessageProps = {
  supportEmail: string
}

export const invalidLinkTitle = 'This link is no longer valid'

// A 404 can mean the link was replaced, its replacement failed to send or the account was removed,
// so this must not promise that a newer email exists.
export const InvalidLinkMessage = ({ supportEmail }: InvalidLinkMessageProps) => (
  <>
    <p>
      If we have sent you a newer email, use the link in that one. Check your spam or junk folder.
    </p>
    <p>
      If you do not have a newer email, contact the UKPS support team at{' '}
      <a href={`mailto:${supportEmail}`}>{supportEmail}</a>.
    </p>
  </>
)
