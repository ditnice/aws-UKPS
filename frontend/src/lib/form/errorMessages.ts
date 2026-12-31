// The default limit of a single-line record form answer; mirrors ControlRules.DefaultMaxLength.
export const maxRecordTextLength = 2000

// The default limit of a multi-line answer; mirrors ControlRules.TextareaMaxLength.
export const maxRecordTextareaLength = 20000

export const errorMessages = {
  // Authentication
  incorrectMfaCode: 'The code is incorrect',
  incorrectPassword: 'The password you entered is incorrect',
  mfaRequiredToConfirmIdentity:
    'You need to set up two-factor authentication before you can confirm your identity.',
  mfaCodeRequestFailed: 'We could not request a new security code. Try again later.',
  mfaResetRequestFailed:
    'We could not request a multi-factor authentication reset. Try again later.',
  mfaResetSignInExpired:
    'Your sign-in has expired. Return to the sign-in page and sign in again to request a link.',
  tooManyMfaResetAttempts:
    'Too many attempts to reset your multi-factor authentication. Try again later.',
  mfaCodeVerificationFailed: 'We could not verify your authentication code. Try again later.',
  tooManyMfaCodeRequests: 'Too many security codes have been requested. Try again later.',
  tooManyInvalidMfaCodes:
    'The security code was not accepted. Enter your password again to continue.',
  tooManyIdentityAttempts: 'Too many attempts. Please try again later.',

  // Required
  organisationNameRequired: 'Enter the organisation name',
  addressRequired: 'Enter organisation address',
  organisationEmailRequired: 'Enter an email address',
  organisationPhoneRequired: 'Enter the head office phone number',

  //// Setup
  personalFullNameRequired: 'Enter your full name',
  personalEmailRequired: 'Enter your email address',
  workEmailRequired: 'Enter your work email address',
  personalContactNumberRequired: 'Enter your contact number',
  personalPhoneRequired: 'Enter your phone number',
  passwordRequired: 'Enter your password',
  securityCodeRequired: 'Enter your security code',
  organisationRequired: 'Select an organisation',

  //// Organisation registration
  registeringOrganisationNameRequired: 'Enter your organisation name',
  organisationAlreadyRegistered:
    'This organisation is already registered. Contact your champion user or the UK PharmaScan helpdesk for access.',
  headOfficeAddressRequired: 'Enter your organisation’s address',
  phoneNumberRequired: 'Enter a phone number',
  signingAuthorityNameRequired: 'Enter the full name of the signing authority',
  signingAuthorityRoleRequired: 'Enter the role of the signing authority',

  //// Onboarding
  userNameRequired: 'Enter their full name',
  userEmailRequired: 'Enter an email address',
  userContactNumberRequired: 'Enter their contact number',

  //// Records
  companyCodeRequired: 'Enter company code',
  genericNameRequired: 'Enter generic name',
  recordTitleRequired: 'Enter a record title',

  // Formatting
  emailFormat: 'Enter an email address in the correct format, like name@example.com',
  phoneFormat: 'Enter a phone number, like 01632 960 001, 07700 900 982 or +44 808 157 0192',
  securityCodeFormat: 'Enter a 6-digit security code',
  passwordFormat: 'Password must be at least 8 characters long',

  organisationNameTaken: 'An organisation with this name already exists. Enter a different name.',

  passwordTooLong: 'Your password must be 256 characters or less',
  passwordWhitespace: 'Your password cannot contain spaces',

  genericNamesDistinct: 'Generic names must be distinct',
  companyCodeTooLong: `Company code must be ${maxRecordTextLength} characters or fewer`,
  brandedNameTooLong: `Branded name must be ${maxRecordTextLength} characters or fewer`,
  genericNameTooLong: `Generic name must be ${maxRecordTextLength} characters or fewer`,
  otherIdentifierTooLong: `Identifier must be ${maxRecordTextLength} characters or fewer`,
  recordTitleTooLong: 'Record title must be between 1 and 100 characters',

  // Data retrieval
  failedToRetrieveCurrentUser: 'Failed to retrieve the current user.',
  failedToRetrieveUser: 'Failed to retrieve the user.',
  anErrorOccurredWhenTryingToRetrieveTheUserMembershipRequest:
    'An error occurred when trying to retrieve the user membership request',

  updatingUserDetailsError: 'An error occurred when updating user details.',
  creatingNewRecordError: 'An error occurred when creating a new medicine record.',
  creatingNewRecordOutcomeUnknown: 'We could not confirm whether your medicine record was created.',

  genericWithRetry: 'An unexpected error occurred. Please try again.',

  // Resetting password
  confirmationCodeRequired: 'Enter the confirmation code',

  //Changing password
  currentPasswordRequired: 'Enter your current password',
  newPasswordRequired: 'Enter your new password',
  tooManyChangePasswordAttempts: 'Too many password change requests. Please try again later.',
  changePasswordFailed: 'Unable to change your password. Please try again later.',
  changePasswordOutcomeUnknown:
    'Something went wrong and your password may have been changed. Try signing in with your new password before trying again.',
} as const
