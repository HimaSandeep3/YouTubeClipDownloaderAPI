import { formatTime, parseTime } from '../lib/clips.js'

export default function ClipCard({ number, clip, problem, duration, getTime, canRemove, onChange, onSeek, onPlay, onRemove }) {
  const start = parseTime(clip.start)
  const end = parseTime(clip.end)
  const canSeek = duration !== null

  function slide(side, value) {
    const limited = side === 'start'
      ? Math.max(0, Math.min(value, (end ?? duration) - 0.1))
      : Math.min(duration, Math.max(value, (start ?? 0) + 0.1))
    onChange({ [side]: formatTime(limited) })
    onSeek(limited)
  }

  return (
    <li className="clip">
      <div className="clip-head">
        <h3>Clip {number}</h3>
        <span className="length">{end > start && `${formatTime(end - start)} long`}</span>
        {canSeek && <button type="button" className="link" aria-label={`Play clip ${number}`} disabled={problem !== null} onClick={() => onPlay(start, end)}>Play</button>}
        {canRemove && <button type="button" className="link" aria-label={`Remove clip ${number}`} onClick={onRemove}>Remove</button>}
      </div>

      {canSeek && (
        <div className="slider" style={{ '--from': Math.min(1, start / duration), '--to': Math.min(1, end / duration) }}>
          {[['start', start], ['end', end]].map(([side, value]) => (
            <input
              key={side}
              type="range"
              aria-label={`Clip ${number} ${side}`}
              aria-valuetext={clip[side]}
              min="0"
              max={duration}
              step="0.1"
              value={value ?? 0}
              onChange={(event) => slide(side, Number(event.target.value))}
            />
          ))}
        </div>
      )}

      <div className="times">
        {[['start', 'Start'], ['end', 'End']].map(([side, name]) => (
          <div key={side}>
            <label>
              {name}
              <input
                type="text"
                autoComplete="off"
                value={clip[side]}
                aria-invalid={problem !== null}
                onChange={(event) => onChange({ [side]: event.target.value })}
              />
            </label>
            {canSeek && (
              <button type="button" className="button small" onClick={() => onChange({ [side]: formatTime(getTime()) })}>
                Set {side} here
              </button>
            )}
          </div>
        ))}
      </div>
      {problem && <p className="problem" role="alert">{problem}</p>}
    </li>
  )
}
