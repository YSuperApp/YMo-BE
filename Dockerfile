# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY YMo-BE.csproj ./
RUN dotnet restore YMo-BE.csproj
COPY . ./
RUN dotnet publish YMo-BE.csproj --configuration Release --no-restore \
    --output /out/api /p:UseAppHost=false

FROM build AS migration-build
RUN dotnet tool install dotnet-ef --tool-path /tools --version 8.0.34
RUN mkdir -p /out/migrations \
    && /tools/dotnet-ef migrations bundle --project YMo-BE.csproj \
    --configuration Release --no-build --output /out/migrations/efbundle

FROM python:3.13-slim-bookworm AS face-build
WORKDIR /face-service
COPY FaceVerification/requirements.txt ./
RUN pip install --no-cache-dir -r requirements.txt
COPY FaceVerification/models-manifest.json FaceVerification/download_models.py ./
COPY FaceVerification/licenses ./licenses
RUN python download_models.py
COPY FaceVerification/app.py FaceVerification/verifier.py ./

FROM mcr.microsoft.com/dotnet/aspnet:8.0-bookworm-slim AS runtime-base
# The runtime image does not include an HTTP probe by default.
RUN apt-get update \
    && apt-get install --yes --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
RUN mkdir -p /app/storage/private && chown "$APP_UID:$APP_UID" /app/storage/private
USER $APP_UID

FROM runtime-base AS migrations
COPY --from=migration-build /out/migrations/efbundle ./efbundle
COPY --from=build /out/api/appsettings.json ./appsettings.json
ENTRYPOINT ["./efbundle"]

FROM runtime-base AS api
USER root
RUN apt-get update \
    && apt-get install --yes --no-install-recommends libglib2.0-0 libgomp1 tini \
       libbz2-1.0 libexpat1 libffi8 liblzma5 libsqlite3-0 libuuid1 \
    && rm -rf /var/lib/apt/lists/*
COPY --from=face-build /usr/local/ /usr/local/
RUN ldconfig
COPY --from=face-build /face-service/ /app/face-service/
COPY FaceVerification/container_start.py FaceVerification/container_health.py /app/
COPY --from=build /out/api/ ./
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DriverFace__Provider=SelfHosted \
    DriverFace__ServiceUrl=http://127.0.0.1:8091/ \
    PYTHONDONTWRITEBYTECODE=1 PYTHONUNBUFFERED=1 OPENCV_IO_MAX_IMAGE_PIXELS=16000000
USER $APP_UID
EXPOSE 8080
HEALTHCHECK --interval=15s --timeout=5s --start-period=30s --retries=5 \
    CMD ["python", "/app/container_health.py"]
ENTRYPOINT ["/usr/bin/tini", "--", "python", "/app/container_start.py"]
