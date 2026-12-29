// Kept apart from Badge.tsx so that the Payload config can use it without loading its styles.
export const badgeColours = [
  'blue',
  'purple',
  'bright-purple',
  'red',
  'green',
  'black',
  'grey',
] as const

export type BadgeColour = (typeof badgeColours)[number]
