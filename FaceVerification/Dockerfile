FROM python:3.13-slim-bookworm
ENV PYTHONDONTWRITEBYTECODE=1 PYTHONUNBUFFERED=1 OPENCV_IO_MAX_IMAGE_PIXELS=16000000
WORKDIR /app
RUN apt-get update && apt-get install -y --no-install-recommends libglib2.0-0 libgomp1 \
    && rm -rf /var/lib/apt/lists/* && useradd --uid 10001 --create-home face
COPY requirements.txt ./
RUN pip install --no-cache-dir -r requirements.txt
COPY models-manifest.json download_models.py ./
COPY licenses ./licenses
RUN python download_models.py
COPY app.py verifier.py ./
USER 10001
EXPOSE 8000
HEALTHCHECK --interval=20s --timeout=3s --start-period=40s --retries=4 \
  CMD python -c "import urllib.request; urllib.request.urlopen('http://127.0.0.1:8000/health',timeout=2)" || exit 1
CMD ["python", "-m", "uvicorn", "app:app", "--host", "0.0.0.0", "--port", "8000", "--workers", "1", "--limit-concurrency", "4", "--no-access-log"]
