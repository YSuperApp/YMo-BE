import asyncio
from contextlib import asynccontextmanager
from datetime import datetime, timezone
import hashlib
import hmac
import os
from pathlib import Path
import tempfile
import time
from uuid import UUID, uuid4

from fastapi import Depends, FastAPI, File, Form, HTTPException, UploadFile
from fastapi.security import HTTPAuthorizationCredentials, HTTPBearer
from starlette.concurrency import run_in_threadpool
from verifier import FaceEngine, VerificationError

MAX_VIDEO = 10 * 1024 * 1024
MAX_REFERENCE = 5 * 1024 * 1024
token = os.getenv("FACE_SERVICE_TOKEN", "")
engine = None
gate = asyncio.Semaphore(1)
seen = {}

@asynccontextmanager
async def lifespan(_):
    global engine
    if len(token) < 32:
        raise RuntimeError("FACE_SERVICE_TOKEN must have at least 32 characters")
    engine = FaceEngine(Path(__file__).parent / "models")
    yield

app = FastAPI(lifespan=lifespan, docs_url=None, redoc_url=None, openapi_url=None)
bearer = HTTPBearer(auto_error=False)

def authorize(credentials: HTTPAuthorizationCredentials = Depends(bearer)):
    if not credentials or not token or not hmac.compare_digest(credentials.credentials, token):
        raise HTTPException(401, "Unauthorized")

@app.middleware("http")
async def bounded_body(request, call_next):
    if request.method == "POST":
        if not token or not hmac.compare_digest(request.headers.get("authorization", ""), "Bearer " + token):
            from starlette.responses import JSONResponse
            return JSONResponse({"detail": "Unauthorized"}, status_code=401)
        try:
            size = int(request.headers.get("content-length", "0"))
        except ValueError:
            from starlette.responses import JSONResponse
            return JSONResponse({"detail": "Invalid content length"}, status_code=400)
        if size <= 0 or size > MAX_VIDEO + MAX_REFERENCE + 65536:
            from starlette.responses import JSONResponse
            return JSONResponse({"detail": "Request size invalid"}, status_code=413)
    return await call_next(request)

@app.get("/health")
def health():
    if engine is None:
        raise HTTPException(503, "Models unavailable")
    return {"status": "ready"}

async def read_bounded(upload, limit):
    data = bytearray()
    while chunk := await upload.read(65536):
        data.extend(chunk)
        if len(data) > limit:
            raise HTTPException(413, "File too large")
    if not data:
        raise HTTPException(400, "Empty file")
    return bytes(data)

@app.post("/verify", dependencies=[Depends(authorize)])
async def verify(driver_id: UUID = Form(...), request_id: UUID = Form(...), motion: str = Form(...),
                 video: UploadFile = File(...), reference: UploadFile = File(...)):
    if motion not in ("steady", "closer", "farther"):
        raise HTTPException(400, "Invalid challenge")
    video_bytes = await read_bounded(video, MAX_VIDEO)
    reference_bytes = await read_bounded(reference, MAX_REFERENCE)
    if len(video_bytes) < 12 or video_bytes[4:8] != b"ftyp":
        raise HTTPException(422, "VIDEO_INVALID")
    digest = hashlib.sha256(video_bytes).hexdigest()
    if gate.locked():
        raise HTTPException(503, "Service busy")
    async with gate:
        now = time.monotonic()
        for key in list(seen):
            if seen[key] < now:
                seen.pop(key, None)
        if digest in seen:
            raise HTTPException(409, "VIDEO_ALREADY_USED")
        seen[digest] = now + 600
        path = None
        try:
            with tempfile.NamedTemporaryFile(suffix=".mp4", delete=False) as temporary:
                path = Path(temporary.name)
                temporary.write(video_bytes)
            similarity, real_score = await run_in_threadpool(engine.verify, path, reference_bytes, motion)
            return {"driverId": str(driver_id), "requestId": str(request_id), "referenceId": str(uuid4()),
                    "verifiedAt": datetime.now(timezone.utc).isoformat(), "faceMatched": True, "livenessPassed": True,
                    "similarity": similarity, "realScore": real_score}
        except VerificationError as error:
            raise HTTPException(422, error.code) from None
        finally:
            if path is not None:
                path.unlink(missing_ok=True)
            await video.close()
            await reference.close()
