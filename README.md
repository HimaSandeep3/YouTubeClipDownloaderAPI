# ClipMaker

Turn a long video into short clips, YouTube Shorts and captioned videos, right in your browser.

Upload your own video, choose the start and end, and download only the part you need. It is made for local creators, coaching centres and event videographers.

![Choosing a clip in ClipMaker](docs/screenshots/editor.jpg)

## What it does

- **Cuts clips:** make up to 10 clips from one video in one go.
- **Makes Shorts:** turns a wide video into a vertical one.
- **Adds captions:** in Telugu, Hindi or English, on the video or as an SRT file.
- **Evens out the volume:** makes quiet and loud parts closer to each other.

## How to use it

1. Upload your video.
2. Drag the slider, or type the start and end times.
3. Choose a shape, and captions if you want them.
4. Make the clip and download it.

You get an MP4 file. If there are several files, you get one ZIP.

| Your clip is ready | The finished Short |
|---|---|
| <img src="docs/screenshots/ready.jpg" alt="A finished clip ready to download" width="560"> | <img src="docs/screenshots/short.jpg" alt="A vertical Short with a caption" width="200"> |

The teacher in these pictures is AI-generated, and the captions are sample text.

## Try it online

You need a GitHub account. ClipMaker runs in your own GitHub Codespace, which has free hours every month.

1. [Open ClipMaker in Codespaces](https://codespaces.new/HimaSandeep3/YouTubeClipDownloaderAPI/tree/clip-maker) and click **Create codespace**.
2. In the terminal, run:

   ```
   bash deploy/codespace.sh
   ```

3. Paste your Sarvam AI key for captions, or press Enter to skip.
4. Open the link it shows.

To share the link, open the **PORTS** tab, right-click port 8080, and choose **Port Visibility > Public**. The link works only while the codespace is running. Stop the codespace when you finish, to save your free hours.

## Run it on your PC

First, download the project:

```
git clone -b clip-maker https://github.com/HimaSandeep3/YouTubeClipDownloaderAPI.git
cd YouTubeClipDownloaderAPI
```

### Easy way: Docker

Install [Docker Desktop](https://www.docker.com/products/docker-desktop/), then run:

```
docker compose -f deploy/compose.yaml up --build
```

Open http://localhost:8080

### For developers

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download), [Node.js 24](https://nodejs.org) and [FFmpeg](https://ffmpeg.org/download.html).

Start the API:

```
dotnet run
```

Start the website in a second terminal:

```
cd web
npm install
npm run dev
```

Open http://localhost:5173

## Turn on captions

Captions need an API key from [Sarvam AI](https://www.sarvam.ai). Everything else works without one.

| How you run it | How to add the key |
|---|---|
| Codespaces | Paste it when the script asks |
| Docker, in Command Prompt | Run `set SARVAM_API_KEY=your-key` before the `docker compose` command |
| `dotnet run` | Run `dotnet user-secrets set "Captions:ApiKey" "your-key"` once |

Never put your key in a file that you commit.

## Limits

| What | Limit |
|---|---|
| Video | 200 MB and 60 minutes, in MP4, MOV, MKV or WebM |
| One clip | 10 minutes |
| One Short | 3 minutes |
| All clips together | 20 minutes |
| Captions | 60 minutes of video a day |

You can change these in `appsettings.json`.

## Privacy

Your video and clips are deleted from the server after each request. If you turn on captions, the sound of your clips is sent to Sarvam AI.

Please use only videos that you own or have permission to use.

## Built with

- **Website:** React and Vite
- **API:** ASP.NET Core (.NET 10)
- **Video:** FFmpeg
- **Captions:** Sarvam AI
- **Hosting:** Docker, Caddy and GitHub Codespaces

## Run the tests

```
dotnet test tests/YouTubeClipDownloaderAPI.Tests
cd web
npm test
```

Tests that work on real videos are skipped if FFmpeg is not installed.
