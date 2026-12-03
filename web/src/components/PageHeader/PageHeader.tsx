import type { ReactNode } from 'react'
import { addDays, localDate, localTime } from '../../dates'
import './PageHeader.css'

interface Props {
  title: string
  /** The date shown, once it has loaded. The day buttons wait for it. */
  date: string | null
  /** The API's "now", once it has loaded. */
  now: string | null
  loading: boolean
  onGoToDate: (date: string | null) => void
  /** The rest of the line under the title. */
  children?: ReactNode
  /** Buttons before the day arrows, e.g. "+ New session". */
  actions?: ReactNode
}

/** The title, the line under it, and ← / Today / → to move between days. */
export function PageHeader({ title, date, now, loading, onGoToDate, children, actions }: Props) {
  const isToday = date !== null && now !== null && localDate(now) === date
  const previousDate = date && addDays(date, -1)
  const nextDate = date && addDays(date, 1)
  return (
    <header className="top">
      <div>
        <h1>{title}</h1>
        <p className="top__sub">
          {isToday && <>Now {localTime(now)} · </>}
          {children}
          {loading && <span className="top__loading"> · loading…</span>}
        </p>
      </div>
      {actions && <div className="top__actions">{actions}</div>}
      <nav className="top__nav" aria-label="Day">
        <button type="button" onClick={() => previousDate && onGoToDate(previousDate)} disabled={!date}>
          ←
        </button>
        <button type="button" onClick={() => onGoToDate(null)}>
          Today
        </button>
        <button type="button" onClick={() => nextDate && onGoToDate(nextDate)} disabled={!date}>
          →
        </button>
      </nav>
    </header>
  )
}
