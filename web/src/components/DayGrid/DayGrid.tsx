import type { CSSProperties } from 'react'
import type { DaySessions, Session } from '../../api'
import { localDate } from '../../dates'
import { layoutDay, minutesOf, OPENING, rowCount } from '../../layout'
import { SessionCard } from '../SessionCard/SessionCard'
import './DayGrid.css'

interface Props {
  day: DaySessions
  /** The grid's columns, in order (GET /api/rooms). */
  roomIds: string[]
  tutorColour: (tutorId: string) => string
  onGoToDate: (date: string) => void
  onSelect: (session: Session) => void
  /** The session open in the booking panel, if any. */
  selectedSessionId: string | null
}

export function DayGrid({ day, roomIds, tutorColour, onGoToDate, onSelect, selectedSessionId }: Props) {
  const rows = rowCount(OPENING)
  const opens = minutesOf(`T${OPENING.opens}`)
  const placements = layoutDay(day.sessions, roomIds)

  const labels = Array.from({ length: rows / 2 }, (_, index) => opens + index * 30)
  const nowRow = localDate(day.now) === day.date ? (minutesOf(day.now) - opens) / OPENING.stepMin : null
  const isNowVisible = nowRow !== null && nowRow >= 0 && nowRow <= rows

  const gridStyle = { '--rooms': roomIds.length, '--rows': rows } as CSSProperties

  return (
    <div className="grid" style={gridStyle}>
      <div className="grid__corner" />
      {roomIds.map((id, index) => (
        <div key={id} className="grid__room" style={{ gridColumn: index + 2 }}>
          {id}
        </div>
      ))}

      {labels.map((minutes, index) => (
        <div
          key={minutes}
          className={`grid__line ${minutes % 60 === 0 ? 'grid__line--hour' : ''}`}
          style={{ gridRow: index * 2 + 2 }}
        >
          <span className="grid__time">
            {String(Math.floor(minutes / 60)).padStart(2, '0')}:{String(minutes % 60).padStart(2, '0')}
          </span>
        </div>
      ))}

      {day.sessions.map((session) => {
        const isSelected = session.id === selectedSessionId
        return (
          <SessionCard
            key={session.id}
            session={session}
            placement={placements.get(session.id)}
            tutorColour={tutorColour(session.tutorId)}
            shownDate={day.date}
            now={day.now}
            onGoToDate={onGoToDate}
            onSelect={onSelect}
            isSelected={isSelected}
          />
        )
      })}

      {isNowVisible && (
        <div
          className="grid__now"
          style={{ gridRow: Math.floor(nowRow) + 2, top: `${(nowRow % 1) * 100}%` }}
          title={`Now: ${day.now.slice(11, 16)}`}
        />
      )}
    </div>
  )
}
