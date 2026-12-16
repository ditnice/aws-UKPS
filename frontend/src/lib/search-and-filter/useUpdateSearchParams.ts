'use client'

import { usePathname, useRouter, useSearchParams } from 'next/navigation'
import { useEffect, useRef } from 'react'

export function useUpdateSearchParams() {
  const router = useRouter()
  const pathname = usePathname()
  const searchParams = useSearchParams()

  // searchParams only changes once a pushed navigation lands, so a change made before then must
  // build on the last URL pushed here, or it would drop the earlier change. `pushed` tells our
  // own navigations landing apart from someone else's, such as a sort link, which resets this.
  // The latest URL landing resets it too, so it only ever holds one burst of quick changes.
  const pendingSearch = useRef<{ latest: string; pushed: Set<string> } | null>(null)

  useEffect(() => {
    const pending = pendingSearch.current
    const current = searchParams.toString()
    if (pending && (current === pending.latest || !pending.pushed.has(current))) {
      pendingSearch.current = null
    }
  }, [searchParams])

  // Every filter change resets to the first page, as the previous page may no
  // longer exist within the newly filtered results.
  function updateParams(mutate: (params: URLSearchParams) => void) {
    const pending = pendingSearch.current
    const params = new URLSearchParams(pending?.latest ?? searchParams.toString())
    mutate(params)
    params.set('page', '1')

    const search = params.toString()
    pendingSearch.current = { latest: search, pushed: new Set(pending?.pushed).add(search) }
    router.push(`${pathname}?${search}`, { scroll: false })
  }

  return updateParams
}
