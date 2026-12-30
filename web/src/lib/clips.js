// These match the "Clips" settings of the API, which checks everything again
export const LIMITS = {
  fileMb: 200,
  videoMinutes: 60,
  clipMinutes: 10,
  shortMinutes: 3,
  clips: 10,
  totalMinutes: 20,
}

export const VIDEO_TYPES = ['.mp4', '.mov', '.mkv', '.webm']

/** Reads 90, 1:30 or 0:01:30 as seconds. Returns null when the time is not valid. */
export function parseTime(text) {
  const match = /^(?:(?:(\d{1,2}):)?(\d{1,3}):)?(\d{1,5}(?:\.\d{1,3})?)$/.exec(text.trim())
  if (!match) return null
  const [hours, minutes, seconds] = match.slice(1).map((part) => Number(part ?? 0))
  if (match[2] !== undefined && seconds >= 60) return null
  if (match[1] !== undefined && minutes >= 60) return null
  return hours * 3600 + minutes * 60 + seconds
}

/** Writes seconds as 1:30 or 1:01:30.5, rounding down to a tenth of a second. */
export function formatTime(value) {
  const tenths = Math.floor(value * 10 + 1e-6)
  const hours = Math.floor(tenths / 36000)
  const minutes = Math.floor(tenths / 600) % 60
  const seconds = Math.floor(tenths / 10) % 60
  const pad = (number) => String(number).padStart(2, '0')
  const start = hours > 0 ? `${hours}:${pad(minutes)}` : `${minutes}`
  return `${start}:${pad(seconds)}${tenths % 10 ? `.${tenths % 10}` : ''}`
}

export function checkFile(file) {
  if (!VIDEO_TYPES.some((type) => file.name.toLowerCase().endsWith(type))) return 'Use an MP4, MOV, MKV or WebM video.'
  if (file.size === 0) return 'This video file is empty.'
  if (file.size > LIMITS.fileMb * 1024 * 1024) return `The video can be up to ${LIMITS.fileMb} MB. This one is ${Math.ceil(file.size / 1024 / 1024)} MB.`
  return null
}

/** Returns the problem with a clip, or null. The duration is null when the browser cannot read the video. */
export function checkClip({ start, end }, duration, isShort) {
  const from = parseTime(start)
  const to = parseTime(end)
  const maxMinutes = isShort ? LIMITS.shortMinutes : LIMITS.clipMinutes
  if (from === null || to === null) return 'Write times like 1:30 or 0:01:30.'
  if (to <= from) return 'The end must be after the start.'
  if (duration !== null && to > duration + 0.5) return `The video ends at ${formatTime(duration)}.`
  if (to - from > maxMinutes * 60) return `A ${isShort ? 'Short' : 'clip'} can be up to ${maxMinutes} minutes long.`
  return null
}

export function totalSeconds(clips) {
  return clips.reduce((total, { start, end }) => total + Math.max(0, (parseTime(end) ?? 0) - (parseTime(start) ?? 0)), 0)
}
