import { useState } from 'react'
import { LIMITS, VIDEO_TYPES } from '../lib/clips.js'

export default function VideoPicker({ error, onPick }) {
  const [isOver, setIsOver] = useState(false)

  function drop(event) {
    event.preventDefault()
    setIsOver(false)
    const file = event.dataTransfer.files[0]
    if (file) onPick(file)
  }

  return (
    <section className="intro">
      <h1>Cut the best parts out of your video</h1>
      <p>Pick the moments you want, turn them into Shorts, and add captions in Telugu, Hindi or English.</p>
      <label
        className={`drop ${isOver ? 'is-over' : ''}`}
        onDragOver={(event) => { event.preventDefault(); setIsOver(true) }}
        onDragLeave={() => setIsOver(false)}
        onDrop={drop}
      >
        <input
          type="file"
          className="visually-hidden"
          accept={['video/*', ...VIDEO_TYPES].join(',')}
          onChange={(event) => {
            const file = event.target.files[0]
            event.target.value = ''
            if (file) onPick(file)
          }}
        />
        <span className="button primary">Choose a video</span>
        <span className="drop-hint">or drop it here</span>
        <small>MP4, MOV, MKV or WebM. Up to {LIMITS.fileMb} MB and {LIMITS.videoMinutes} minutes.</small>
      </label>
      {error && <p className="message error" role="alert">{error}</p>}
      <p className="fine-print">Only use videos that you made or have permission to use. Your video is deleted from the server after your clips are sent.</p>
    </section>
  )
}
