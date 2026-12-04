# Olympus sync service image (multi-user sync Stage 5, D212). Build from the repository root:
#   docker build -f deploy/Dockerfile -t olympus-sync .
# Only the service, the contracts and the build props go into the build (deploy/Dockerfile.dockerignore).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props ./
COPY Olympus.Sync.Contracts/Olympus.Sync.Contracts.csproj Olympus.Sync.Contracts/
COPY Olympus.SyncService/Olympus.SyncService.csproj Olympus.SyncService/
RUN dotnet restore Olympus.SyncService/Olympus.SyncService.csproj
COPY Olympus.Sync.Contracts/ Olympus.Sync.Contracts/
COPY Olympus.SyncService/ Olympus.SyncService/
RUN dotnet publish Olympus.SyncService/Olympus.SyncService.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app ./
COPY deploy/healthcheck.sh /app/healthcheck.sh

# The data folder belongs to the image's unprivileged "app" user, so a new named volume starts with that owner.
RUN chmod 0555 /app/healthcheck.sh && mkdir -p /data && chown app:app /data && chmod 0700 /data

ENV ASPNETCORE_HTTP_PORTS=8080 \
    Sync__DataFolder=/data
USER app
VOLUME /data
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 CMD ["/app/healthcheck.sh"]
ENTRYPOINT ["dotnet", "Olympus.SyncService.dll"]
