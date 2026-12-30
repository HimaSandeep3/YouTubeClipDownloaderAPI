import { useEffect, useState } from 'react'
import { formatTime } from '../lib/clips.js'

export default function Job({ job, onCancel }) {
  if (job.stage === 'working') return <Working progress={job.progress} onCancel={onCancel} />
  if (job.stage === 'failed') return <p className="message error" role="alert">{job.message}</p>
  if (job.stage !== 'done') return null

  const { url, name, isZip } = job.result
  return (
    <div className="job">
      <h2 role="status">{isZip ? 'Your files are ready' : 'Your clip is ready'}</h2>
      {!isZip && <video src={url} controls playsInline aria-label="Your finished clip" />}
      <a className="button primary" href={url} download={name}>Download {isZip ? 'ZIP file' : 'MP4'}</a>
    </div>
  )
}

function Working({ progress, onCancel }) {
  const [seconds, setSeconds] = useState(0)
  const isUploading = progress < 1

  useEffect(() => {
    if (isUploading) return
    const timer = setInterval(() => setSeconds((value) => value + 1), 1000)
    return () => clearInterval(timer)
  }, [isUploading])

  return (
    <div className="job">
      <h2 role="status">{isUploading ? 'Uploading your video' : 'Making your clips'}</h2>
      <progress value={isUploading ? progress : undefined} aria-label="Progress" />
      <p>{isUploading ? `${Math.floor(progress * 100)}%` : `Time so far: ${formatTime(seconds)}. Long clips can take several minutes. Keep this page open.`}</p>
      <button type="button" className="button" onClick={onCancel}>Cancel</button>
    </div>
  )
}
