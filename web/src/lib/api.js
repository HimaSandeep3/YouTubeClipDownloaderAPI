const API_URL = (import.meta.env.VITE_API_URL ?? '').replace(/\/$/, '')

/**
 * Uploads the video and waits for the finished clips.
 * XMLHttpRequest is used because fetch cannot report upload progress.
 */
export function makeClips({ file, clips, format, captions, language, normalizeAudio }, { onProgress, signal }) {
  const form = new FormData()
  for (const clip of clips) {
    form.append('startTime', clip.start.trim())
    form.append('endTime', clip.end.trim())
  }
  form.append('format', format)
  form.append('captions', captions)
  form.append('captionLanguage', language)
  form.append('normalizeAudio', normalizeAudio)
  form.append('video', file)

  return new Promise((resolve, reject) => {
    const request = new XMLHttpRequest()
    request.open('POST', `${API_URL}/api/clips`)
    request.responseType = 'blob'
    request.upload.onprogress = (event) => event.lengthComputable && onProgress(event.loaded / event.total)
    request.upload.onload = () => onProgress(1)
    request.onload = async () => {
      if (request.status !== 200) return reject(new Error(await readProblem(request.response)))
      const isZip = request.response.type === 'application/zip'
      const name = /filename="?([^";]+)/.exec(request.getResponseHeader('Content-Disposition') ?? '')?.[1]
      resolve({ blob: request.response, isZip, name: name ?? (isZip ? 'clips.zip' : 'clip.mp4') })
    }
    request.onerror = () => reject(new Error('The connection to the server was lost. Check your internet and try again in a few minutes.'))
    request.onabort = () => reject(new DOMException('Cancelled', 'AbortError'))
    signal.addEventListener('abort', () => request.abort())
    request.send(form)
  })
}

async function readProblem(response) {
  try {
    const { errors, detail } = JSON.parse(await response.text())
    const message = errors ? [...new Set(Object.values(errors).flat())].join(' ') : detail
    if (message) return message
  } catch {
    // The answer came from something other than the API, such as the hosting service
  }
  return 'Something went wrong on the server. Please try again.'
}
