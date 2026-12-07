import asyncio
from contextlib import asynccontextmanager
import logging

from fastapi import FastAPI, HTTPException
from pydantic import BaseModel, ConfigDict, Field

from .core import ProcessorInputError, resolve_media_path
from .pipeline import WhisperXPipeline
from .settings import ProcessorConfigurationError, Settings

logging.basicConfig(level=logging.INFO)
logger = logging.getLogger(__name__)


def to_camel_case(name: str) -> str:
    first, *rest = name.split("_")
    return first + "".join(part.title() for part in rest)


class ApiModel(BaseModel):
    model_config = ConfigDict(
        alias_generator=to_camel_case,
        populate_by_name=True,
    )


class ProcessRequest(ApiModel):
    job_id: int = Field(gt=0)
    media_key: str = Field(min_length=1)


class ProcessSegment(ApiModel):
    start_seconds: float
    end_seconds: float
    text: str
    speaker_key: str | None


class ProcessSpeaker(ApiModel):
    speaker_key: str


class ProcessResponse(ApiModel):
    segments: list[ProcessSegment]
    speakers: list[ProcessSpeaker]


@asynccontextmanager
async def lifespan(app: FastAPI):
    settings = Settings.from_environment()
    settings.media_root.mkdir(parents=True, exist_ok=True)
    app.state.settings = settings
    app.state.pipeline = WhisperXPipeline(settings)
    app.state.semaphore = asyncio.Semaphore(settings.max_concurrent_jobs)
    yield


app = FastAPI(
    title="SmartTranscription local AI processor",
    version="1.0",
    lifespan=lifespan,
)


@app.get("/health")
async def health() -> dict[str, str]:
    return {"status": "ready"}


@app.post("/v1/process", response_model=ProcessResponse)
async def process(request: ProcessRequest) -> ProcessResponse:
    try:
        settings: Settings = app.state.settings
        media_path = resolve_media_path(settings.media_root, request.media_key)
        async with app.state.semaphore:
            result = await asyncio.to_thread(app.state.pipeline.process, media_path)
        return ProcessResponse.model_validate(result)
    except ProcessorInputError as exception:
        raise HTTPException(status_code=400, detail=str(exception)) from exception
    except ProcessorConfigurationError as exception:
        logger.error("AI processor configuration error: %s", exception)
        raise HTTPException(
            status_code=503,
            detail="The local AI processor is not configured correctly.",
        ) from exception
    except HTTPException:
        raise
    except Exception as exception:
        logger.exception("AI processing failed for job %s.", request.job_id)
        if isinstance(exception, (FileNotFoundError, PermissionError)):
            detail = "The uploaded media could not be read."
        elif isinstance(exception, RuntimeError) and str(exception).startswith(
            ("FFmpeg ", "WhisperX ")
        ):
            detail = str(exception)
        else:
            detail = "AI processing failed. Check local processor logs."
        raise HTTPException(status_code=500, detail=detail) from exception
