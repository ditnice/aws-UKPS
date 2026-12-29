// Kept apart from Tag.tsx so that the Payload config can use it without loading React components.
export const tagColours = [
  'grey',
  'green',
  'teal',
  'blue',
  'purple',
  'magenta',
  'red',
  'orange',
  'yellow',
] as const

export type TagColour = (typeof tagColours)[number]
