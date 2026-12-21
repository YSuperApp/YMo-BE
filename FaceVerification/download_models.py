"""Download pinned model artifacts during setup, never during a verification request."""
import hashlib
import json
from pathlib import Path
import urllib.request

ROOT = Path(__file__).resolve().parent

def download_models():
    target = ROOT / "models"
    target.mkdir(exist_ok=True)
    for model in json.loads((ROOT / "models-manifest.json").read_text(encoding="utf-8")):
        destination = target / model["name"]
        if destination.exists():
            with destination.open("rb") as existing:
                if hashlib.file_digest(existing, "sha256").hexdigest() == model["sha256"]:
                    continue
        temporary = destination.with_suffix(".part")
        try:
            request = urllib.request.Request(model["url"], headers={"User-Agent": "YMo-Face-Setup"})
            with urllib.request.urlopen(request, timeout=90) as source, temporary.open("wb") as output:
                while chunk := source.read(1024 * 1024):
                    output.write(chunk)
            with temporary.open("rb") as data:
                if hashlib.file_digest(data, "sha256").hexdigest() != model["sha256"]:
                    raise RuntimeError("Model checksum mismatch: " + model["name"])
            temporary.replace(destination)
            print("Ready:", model["name"])
        finally:
            temporary.unlink(missing_ok=True)

if __name__ == "__main__":
    download_models()
