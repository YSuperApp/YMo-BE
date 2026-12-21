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

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime-base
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
COPY --from=build /out/api/ ./
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
HEALTHCHECK --interval=15s --timeout=5s --start-period=30s --retries=5 \
    CMD curl --fail --silent --show-error http://127.0.0.1:8080/health || exit 1
ENTRYPOINT ["dotnet", "YMo-BE.dll"]
