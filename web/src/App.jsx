import { useEffect, useRef, useState } from 'react'
import ClipCard from './components/ClipCard.jsx'
import Job from './components/Job.jsx'
import Options from './components/Options.jsx'
import Preview from './components/Preview.jsx'
import VideoPicker from './components/VideoPicker.jsx'
import { makeClips } from './lib/api.js'
import { checkClip, checkFile, formatTime, LIMITS, totalSeconds } from './lib/clips.js'

const NEW_CLIP_SECONDS = 30
const NEW_VIDEO = { canPlay: true, duration: null, width: 16, height: 9 }
const IDLE = { stage: 'idle' }

let nextId = 1
const newClip = (start, end) => ({ id: nextId++, start: formatTime(start), end: formatTime(end) })

export default function App() {
  const [source, setSource] = useState(null)
  const [fileError, setFileError] = useState(null)
  const [video, setVideo] = useState(NEW_VIDEO)
  const [time, setTime] = useState(0)
  const [clips, setClips] = useState([])
  const [options, setOptions] = useState({ format: 'Original', captions: 'None', language: 'Auto', normalizeAudio: false })
  const [job, setJob] = useState(IDLE)
  const videoRef = useRef(null)
  const stopAt = useRef(null)
  const running = useRef(null)

  const isWorking = job.stage === 'working'
  const problems = clips.map((clip) => checkClip(clip, video.duration, options.format !== 'Original'))
  const total = totalSeconds(clips)
  let problem = null
  if (video.duration > LIMITS.videoMinutes * 60) problem = `The video can be up to ${LIMITS.videoMinutes} minutes long.`
  else if (total > LIMITS.totalMinutes * 60) problem = `All clips together can be up to ${LIMITS.totalMinutes} minutes long. Yours are ${formatTime(total)}.`

  useEffect(() => {
    if (!isWorking) return
    const warn = (event) => event.preventDefault()
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [isWorking])

  // A finished download no longer matches once something is changed
  function resetJob() {
    if (job.result) URL.revokeObjectURL(job.result.url)
    setJob(IDLE)
  }

  function pickVideo(file) {
    const error = checkFile(file)
    setFileError(error)
    if (error) return
    setVideo(NEW_VIDEO)
    setTime(0)
    setClips([newClip(0, NEW_CLIP_SECONDS)])
    setSource({ file, url: URL.createObjectURL(file) })
  }

  function changeVideo() {
    URL.revokeObjectURL(source.url)
    resetJob()
    setSource(null)
  }

  function videoLoaded({ duration, videoWidth, videoHeight }) {
    // Sound without a picture means that the browser does not know this kind of video
    if (!videoWidth || !Number.isFinite(duration)) return setVideo({ ...NEW_VIDEO, canPlay: false })
    setVideo({ canPlay: true, duration, width: videoWidth, height: videoHeight })
    setClips([newClip(0, Math.min(NEW_CLIP_SECONDS, duration))])
  }

  function timeChanged(player) {
    setTime(player.currentTime)
    if (stopAt.current !== null && player.currentTime >= stopAt.current) {
      player.pause()
      stopAt.current = null
    }
  }

  function seek(seconds) {
    stopAt.current = null
    videoRef.current.pause()
    videoRef.current.currentTime = seconds
  }

  function play(start, end) {
    seek(start)
    stopAt.current = end
    videoRef.current.play()
  }

  function changeClips(newClips) {
    resetJob()
    setClips(newClips)
  }

  function addClip() {
    const length = video.duration ?? Infinity
    const start = Math.min(time, Math.max(0, length - 1))
    changeClips([...clips, newClip(start, Math.min(start + NEW_CLIP_SECONDS, length))])
  }

  async function submit(event) {
    event.preventDefault()
    resetJob()
    videoRef.current?.pause()
    running.current = new AbortController()
    setJob({ stage: 'working', progress: 0 })
    try {
      const { blob, ...result } = await makeClips({ file: source.file, clips, ...options }, {
        signal: running.current.signal,
        onProgress: (progress) => setJob({ stage: 'working', progress }),
      })
      setJob({ stage: 'done', result: { ...result, url: URL.createObjectURL(blob) } })
    } catch (error) {
      setJob(error.name === 'AbortError' ? IDLE : { stage: 'failed', message: error.message })
    }
  }

  return (
    <>
      <header>
        <img src="/favicon.svg" alt="" width="32" height="32" />
        ClipMaker
      </header>
      <main>
        {!source ? <VideoPicker error={fileError} onPick={pickVideo} /> : (
          <div className="editor">
            <Preview
              videoRef={videoRef}
              url={source.url}
              fileName={source.file.name}
              video={video}
              time={time}
              format={options.format}
              disabled={isWorking}
              onLoad={videoLoaded}
              onFail={() => setVideo({ ...NEW_VIDEO, canPlay: false })}
              onTime={timeChanged}
              onChange={changeVideo}
            />

            <form onSubmit={submit}>
              <fieldset className="all" disabled={isWorking}>
                <section aria-labelledby="clips-title">
                  <h2 id="clips-title">Clips</h2>
                  <ol className="clips">
                    {clips.map((clip, index) => (
                      <ClipCard
                        key={clip.id}
                        number={index + 1}
                        clip={clip}
                        problem={problems[index]}
                        duration={video.duration}
                        getTime={() => videoRef.current.currentTime}
                        canRemove={clips.length > 1}
                        onChange={(change) => changeClips(clips.map((other) => (other === clip ? { ...clip, ...change } : other)))}
                        onSeek={seek}
                        onPlay={play}
                        onRemove={() => changeClips(clips.filter((other) => other !== clip))}
                      />
                    ))}
                  </ol>
                  {clips.length < LIMITS.clips
                    ? <button type="button" className="button" onClick={addClip}>Add another clip</button>
                    : <p className="hint">You can make up to {LIMITS.clips} clips at once.</p>}
                </section>
                <Options options={options} onChange={(change) => { resetJob(); setOptions({ ...options, ...change }) }} />
              </fieldset>

              {problem && <p className="message error" role="alert">{problem}</p>}
              <Job job={job} onCancel={() => running.current.abort()} />
              {!isWorking && job.stage !== 'done' && (
                <button type="submit" className="button primary wide" disabled={problem !== null || problems.some(Boolean)}>
                  Make {clips.length === 1 ? 'my clip' : `${clips.length} clips`}
                </button>
              )}
            </form>
          </div>
        )}
      </main>
    </>
  )
}
