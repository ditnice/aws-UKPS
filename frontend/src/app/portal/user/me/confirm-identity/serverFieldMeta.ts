import { z } from 'zod'

import type { AnyFieldLikeMetaBase } from '@tanstack/react-form-nextjs'

const serverErrorStateSchema = z.object({
  errorMap: z.object({
    onServer: z.object({ fields: z.record(z.string(), z.unknown()) }),
  }),
})

// The same values tanstack gives a new field. Needed because the field may not be mounted
// yet, as when the page is rendered without JavaScript.
const newFieldMeta: AnyFieldLikeMetaBase = {
  isValidating: false,
  isTouched: false,
  isBlurred: false,
  isDirty: false,
  errorMap: {},
  errorSourceMap: {},
  _arrayVersion: 0,
  _pendingValidationsCount: 0,
}

/**
 * The field's meta with the server action's error for it as its `onServer` error, for
 * `mergeForm`'s `fieldMetaBase`. Starts from the field's current meta so that nothing but the
 * server error changes.
 */
export const getServerFieldMeta = ({
  state,
  name,
  currentMeta,
}: {
  state: unknown
  name: string
  currentMeta: AnyFieldLikeMetaBase | undefined
}): AnyFieldLikeMetaBase => {
  const parsed = serverErrorStateSchema.safeParse(state)
  const meta = currentMeta ?? newFieldMeta
  return {
    ...meta,
    errorMap: {
      ...meta.errorMap,
      onServer: parsed.success ? parsed.data.errorMap.onServer.fields[name] : undefined,
    },
  }
}
