import { useSyncExternalStore } from 'react'

import { QaDecision } from '@/client/generated/types.gen'

/** QA's decision as given on the review page, kept for the confirmation page. */
export type QaDecisionAnswers = {
  decision: QaDecision
  details?: string
}

const storageKey = (recordId: number) => `qa-review-decision:${recordId}`

const isDecision = (value: unknown): value is QaDecision =>
  Object.values<unknown>(QaDecision).includes(value)

/** Saves the decision for this tab only. Returns false when the browser blocks storage. */
export function saveQaDecision(recordId: number, answers: QaDecisionAnswers): boolean {
  try {
    sessionStorage.setItem(storageKey(recordId), JSON.stringify(answers))
    return true
  } catch {
    return false
  }
}

export function loadQaDecision(recordId: number): QaDecisionAnswers | undefined {
  try {
    const json = sessionStorage.getItem(storageKey(recordId))
    const value: unknown = json ? JSON.parse(json) : undefined
    if (!value || typeof value !== 'object') {
      return undefined
    }
    const { decision, details } = value as Record<string, unknown>
    if (!isDecision(decision) || (details !== undefined && typeof details !== 'string')) {
      return undefined
    }
    return { decision, details }
  } catch {
    return undefined
  }
}

export function clearQaDecision(recordId: number): void {
  try {
    sessionStorage.removeItem(storageKey(recordId))
  } catch {
    // Nothing to clear when storage is blocked.
  }
}

const subscribe = () => () => undefined

/**
 * The saved decision, read once the page is running in the browser. `isClient` is false while
 * rendering on the server, where nothing has been read yet.
 */
export function useSavedQaDecision(recordId: number) {
  const isClient = useSyncExternalStore(
    subscribe,
    () => true,
    () => false,
  )
  return { isClient, saved: isClient ? loadQaDecision(recordId) : undefined }
}
