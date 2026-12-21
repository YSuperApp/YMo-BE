"""Run local inference with the backend-only token; do not print or copy it into the app."""
import os
from pathlib import Path
import uvicorn

if __name__ == "__main__":
    backend = Path(__file__).resolve().parent.parent
    dotenv = backend / ".env"
    if dotenv.exists():
        for line in dotenv.read_text(encoding="utf-8-sig").splitlines():
            key, separator, value = line.partition("=")
            if separator and key.strip() == "DriverFace__ServiceToken":
                value = value.strip()
                if len(value) >= 2 and value[0] == value[-1] and value[0] in ("'", '"'):
                    value = value[1:-1]
                os.environ.setdefault("FACE_SERVICE_TOKEN", value)
    if len(os.getenv("FACE_SERVICE_TOKEN", "")) < 32:
        raise SystemExit("Configure DriverFace__ServiceToken in the backend .env first.")
    uvicorn.run("app:app", app_dir=str(backend / "FaceVerification"), host="127.0.0.1", port=8091,
                workers=1, limit_concurrency=4, access_log=False)
