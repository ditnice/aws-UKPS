/** Checks every row has one cell per column. Returns an error message, or true when valid. */
export function validateTableRows(columns: unknown, rows: unknown): string | true {
  // While editing, the admin form can pass row counts here rather than the rows themselves.
  if (!Array.isArray(columns) || !Array.isArray(rows)) return true

  const invalidRow = rows.findIndex((row: { cells?: unknown } | null) => {
    const cells = row?.cells
    return !Array.isArray(cells) || cells.length !== columns.length
  })

  return invalidRow === -1
    ? true
    : `Row ${invalidRow + 1} must have one cell for each column (${columns.length}).`
}
