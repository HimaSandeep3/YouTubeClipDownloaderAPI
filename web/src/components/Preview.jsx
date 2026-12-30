import { formatTime } from '../lib/clips.js'

const SKIPS = [-5, -1, 1, 5]

export default function Preview({ videoRef, url, fileName, video, time, format, disabled, onLoad, onFail, onTime, onChange }) {
  const shape = video.width / video.height

  return (
    <section className="preview" aria-label="Your video">
      {video.canPlay ? (
        <>
          <div className="screen">
            <div className="frame" style={{ aspectRatio: shape, '--shape': shape }}>
              <video
                ref={videoRef}
                src={url}
                controls
                playsInline
                preload="metadata"
                onLoadedMetadata={(event) => onLoad(event.currentTarget)}
                onTimeUpdate={(event) => onTime(event.currentTarget)}
                onSeeking={(event) => onTime(event.currentTarget)}
                onError={onFail}
              />
              {format === 'ShortsCrop' && shape > 9 / 16 && <div className="crop" aria-hidden="true" />}
            </div>
          </div>
          <div className="skips">
            {SKIPS.map((seconds) => (
              <button
                key={seconds}
                type="button"
                className="button small"
                aria-label={`${seconds < 0 ? 'Back' : 'Forward'} ${Math.abs(seconds)} seconds`}
                onClick={() => { videoRef.current.currentTime += seconds }}
              >
                {seconds > 0 ? '+' : '\u2212'}{Math.abs(seconds)}s
              </button>
            ))}
            <span className="now">{formatTime(time)}</span>
          </div>
        </>
      ) : (
        <p className="message">Your browser can’t play this video, but you can still make clips. Type the start and end times instead.</p>
      )}

      <div className="file">
        <span title={fileName}>{fileName}</span>
        <button type="button" className="link" disabled={disabled} onClick={onChange}>Change video</button>
      </div>
    </section>
  )
}
