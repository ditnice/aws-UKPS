import { qaDecisions } from '../[recordId]/review/_lib/qaDecisions'

import type { QaDecidedAction } from '../[recordId]/review/_lib/qaDecisions'

const isQaDecidedAction = (value: unknown): value is QaDecidedAction =>
  Object.values(qaDecisions).some((decision) => decision.decidedAction === value)

/** The action the worklist was reached with after a decision, or undefined for anything else. */
export const parseQaDecidedAction = (value: string | string[] | undefined) =>
  isQaDecidedAction(value) ? value : undefined
