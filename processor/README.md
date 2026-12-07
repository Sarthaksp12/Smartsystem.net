# Local transcription processor

The Python service runs WhisperX and pyannote.audio outside the ASP.NET Core API
process. It reads uploaded media from the application content root and returns
timestamped segments with anonymous speaker keys; the .NET backend assigns
`Speaker 1`, `Speaker 2`, etc. and persists the results.

## Requirements

- Python 3.11 (recommended for the pinned ML dependencies; Python 3.15 is not
  supported by this dependency set).
- FFmpeg installed and available on `PATH`, or its executable configured with
  `FFMPEG_PATH`. See the [FFmpeg download page](https://ffmpeg.org/download.html)
  for platform-specific installation options.
- A Hugging Face account and access token. Accept the access terms for the
  [pyannote diarization model](https://huggingface.co/pyannote/speaker-diarization-community-1)
  and its [segmentation model](https://huggingface.co/pyannote/segmentation-3.0)
  on Hugging Face before running inference. The current WhisperX 3.8.x and
  pyannote.audio 4.x pipeline also downloads data from the Community-1 model.
  Create a token with read access.
  Model access is gated by the model publishers; the service cannot grant it.
- SQL Server available to the .NET API. The Python service does not connect to
  the database.

## Install

From the project root in PowerShell:

```powershell
py -3.11 -m venv .venv
.\.venv\Scripts\Activate.ps1
python -m pip install --upgrade pip
pip install -r processor\requirements.txt
```

For CPU-only execution, install the CPU-compatible PyTorch wheels for your
platform before installing `processor\requirements.txt`. For GPU execution,
install the PyTorch build matching the installed CUDA runtime, then set
`DEVICE=cuda`. Use the [official PyTorch installation selector](https://pytorch.org/get-started/locally/)
to choose the appropriate wheel; this project does not assume a particular GPU
or CUDA version. `DEVICE=auto` uses CUDA when available and otherwise selects
CPU.

## Configure and run

Run the service from the **SmartTranscription project root**, not from the
`processor` directory. This is required because the processor uses package
relative imports. Activate the virtual environment where the requirements were
installed; if it is under `processor`, activate it with
`.\processor\.venv\Scripts\Activate.ps1`. The `.env.example` file is a
reference template; the service reads environment variables directly and does
not load `.env` files.

```powershell
$env:PROCESSOR_MEDIA_ROOT = (Resolve-Path .).Path
$token = Read-Host "Hugging Face access token" -AsSecureString
$env:HF_TOKEN = [System.Net.NetworkCredential]::new("", $token).Password
$env:DEVICE = "auto"
python -m uvicorn processor.api:app --host 127.0.0.1 --port 8002
```

The first startup downloads and loads the configured WhisperX and pyannote
models, so it can take a while and requires network access. Keep the processor
bound to loopback; the ASP.NET Core client is configured for a local endpoint.
When the processor reports ready, start the API in a second shell:

```powershell
dotnet run --project .\Smartsystem.csproj
```

The API uses the existing SQL Server connection and schema. Configure
`ConnectionStrings:DefaultConnection` for your environment before startup; do
not put credentials in source control. The hosted .NET worker polls for
`Pending` transcription jobs, calls `POST /v1/process`, and stores returned
segments, timestamps, and speaker associations. Check `GET /health` on port
8002 and the API logs when diagnosing processor startup or processing failures.

## Configuration

| Variable | Default | Purpose |
| --- | --- | --- |
| `PROCESSOR_MEDIA_ROOT` | `..` | Root directory for server-stored uploads; media keys must resolve beneath it. |
| `HF_TOKEN` | Required | Hugging Face token with access to the selected pyannote model. |
| `WHISPER_MODEL` | `small` | WhisperX speech-recognition model. |
| `PYANNOTE_MODEL` | `pyannote/speaker-diarization-community-1` | Gated pyannote diarization model. |
| `WHISPER_LANGUAGE` | `auto` | Language code, or `auto` for detection. |
| `DEVICE` | `auto` | `auto`, `cpu`, or `cuda`. |
| `COMPUTE_TYPE` | `auto` | WhisperX compute type; auto selects `int8` on CPU and `float16` on CUDA. |
| `BATCH_SIZE` | `4` | WhisperX inference batch size; reduce it if memory is limited. |
| `MAX_CONCURRENT_JOBS` | `1` | Maximum in-process inference concurrency. |
| `MIN_SPEAKERS` / `MAX_SPEAKERS` | Unset | Optional diarization speaker-count constraints. |
| `FFMPEG_PATH` | `ffmpeg` | FFmpeg executable. |
| `FFMPEG_TIMEOUT_SECONDS` | `21600` | Maximum time allowed for audio extraction. |

`Processing:ProcessorBaseUrl`, `Processing:WorkerPollIntervalSeconds`, and
`Processing:JobTimeoutMinutes` are configured in `appsettings.json` or the
standard ASP.NET Core configuration providers.

## Limitations

- Diarization distinguishes voices; it does not determine real-world identities.
  Users must assign or confirm speaker display names through the API.
- CPU inference is supported but can be very slow for long recordings.
- A hard process or machine shutdown can leave a job in `Processing`. The
  current schema has no lease/attempt fields, so automatic recovery and retry
  are not implemented.
- Full model inference requires FFmpeg, compatible PyTorch/WhisperX/pyannote
  installations, model downloads, and accepted Hugging Face terms. The unit
  tests validate path containment and result normalization without loading
  models.
