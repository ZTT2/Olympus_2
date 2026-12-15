# Olympus sync service image (multi-user sync Stage 5, D212). Build from the repository root:
#   docker build -f deploy/Dockerfile -t olympus-sync .
# Only the service, the contracts, the browser client and the build props go into the build (deploy/Dockerfile.dockerignore).
# The browser client (Avalonia WebAssembly) is published in its own stage and served by the service at /app/ (BrowserApp).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS browser
# The wasm-tools workload links SkiaSharp's native code into dotnet.native.wasm; without it the page loads and stays black.
# Its Emscripten needs Python on Linux.
RUN apt-get update && apt-get install -y --no-install-recommends python3 && rm -rf /var/lib/apt/lists/* \
    && dotnet workload install wasm-tools
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props ./
COPY Olympus.Sync.Contracts/ Olympus.Sync.Contracts/
# The colours, fonts and logos are the desktop app's own files (Olympus.Browser/SharedLook.props).
COPY Styles/Theme.axaml Styles/
COPY Assets/Fonts/ Assets/Fonts/
COPY Assets/Logos/ Assets/Logos/
COPY Olympus.Browser/ Olympus.Browser/
RUN dotnet publish Olympus.Browser/Olympus.Browser.csproj -c Release -o /browser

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
COPY --from=browser /browser/wwwroot /app/browser/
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
