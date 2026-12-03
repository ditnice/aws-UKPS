import { useMemo, useSyncExternalStore } from 'react'

import { formSchema } from './shared'

const consumed = new Map<string, string | null>()

const readAndClear = (key: string | undefined): string | null => {
  if (!key) return null
  if (consumed.has(key)) return consumed.get(key) ?? null

  let raw: string | null = null
  try {
    raw = sessionStorage.getItem(key)
    sessionStorage.removeItem(key)
  } catch {}

  consumed.set(key, raw)
  return raw
}

const subscribe = () => () => {}

const getServerSnapshot = () => null

const parseEmail = (raw: string | null): string | undefined => {
  if (!raw) return undefined
  try {
    const parsed = formSchema.safeParse(JSON.parse(raw))
    return parsed.success ? parsed.data.value : undefined
  } catch {
    return undefined
  }
}

// Reads (and clears) the email the user entered before being sent to sign in again, so the
// form can be pre-filled when they return. The value is a snapshot taken at first render.
export const useStoredPendingEmail = (key: string | undefined): string | undefined => {
  const raw = useSyncExternalStore(subscribe, () => readAndClear(key), getServerSnapshot)
  return useMemo(() => parseEmail(raw), [raw])
}

export const storePendingEmail = (value: string) => {
  const newKey = crypto.randomUUID()
  try {
    sessionStorage.setItem(newKey, JSON.stringify({ value }))
  } catch {}
  return newKey
}
