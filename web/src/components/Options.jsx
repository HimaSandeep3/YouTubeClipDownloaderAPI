import { LIMITS } from '../lib/clips.js'

const FORMATS = [
  ['Original', 'Same shape', 'Keeps the shape of your video'],
  ['ShortsBlur', 'Short, full picture', 'Vertical, with a blurred background'],
  ['ShortsCrop', 'Short, filled', 'Vertical, with the sides cut off'],
]
const CAPTIONS = [
  ['None', 'No captions'],
  ['OnVideo', 'On the video'],
  ['SrtFile', 'Separate SRT file'],
  ['Both', 'On the video + SRT file'],
]
const LANGUAGES = [
  ['Auto', 'Not sure'],
  ['Telugu', 'Telugu (తెలుగు)'],
  ['Hindi', 'Hindi (हिन्दी)'],
  ['English', 'English'],
]

export default function Options({ options, onChange }) {
  const hasCaptions = options.captions !== 'None'

  return (
    <>
      <fieldset>
        <legend>Shape</legend>
        <div className="formats">
          {FORMATS.map(([value, name, help]) => (
            <label key={value} className="format">
              <input type="radio" name="format" checked={options.format === value} onChange={() => onChange({ format: value })} />
              <span className={`shape ${value}`} aria-hidden="true"><i /></span>
              <span><strong>{name}</strong><small>{help}</small></span>
            </label>
          ))}
        </div>
        {options.format !== 'Original' && <p className="hint">Shorts can be up to {LIMITS.shortMinutes} minutes each.</p>}
      </fieldset>

      <fieldset>
        <legend>Captions and sound</legend>
        <div className="selects">
          <Select label="Captions" choices={CAPTIONS} value={options.captions} onChange={(captions) => onChange({ captions })} />
          {hasCaptions && (
            <Select label="Language spoken in the video" choices={LANGUAGES} value={options.language} onChange={(language) => onChange({ language })} />
          )}
        </div>
        {hasCaptions && (
          <p className="hint">Choosing the language gives better captions. The sound of your clips is sent to Sarvam AI to write them.</p>
        )}
        <label className="check">
          <input type="checkbox" checked={options.normalizeAudio} onChange={(event) => onChange({ normalizeAudio: event.target.checked })} />
          Even out the volume
        </label>
      </fieldset>
    </>
  )
}

function Select({ label, choices, value, onChange }) {
  return (
    <label>
      {label}
      <select value={value} onChange={(event) => onChange(event.target.value)}>
        {choices.map(([choice, name]) => <option key={choice} value={choice}>{name}</option>)}
      </select>
    </label>
  )
}
