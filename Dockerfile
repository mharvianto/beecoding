# Default (last stage, `docker build .`): ONE image, the web app with the judge in-process (gcc/g++ + bubblewrap inside).
# Split setup (docker-compose.split.yml, CONTAINERS.md §4): `--target web-slim` (no compiler) + `--target judge` + Redis,
# and optionally `--target lsp` (IntelliSense; add docker-compose.lsp.yml).
#   docker build -t beecoding .          (add --build-arg BASE_PATH=/beecoding/ behind a sub-path proxy)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
RUN curl -fsSL https://deb.nodesource.com/setup_24.x | bash - && apt-get install -y --no-install-recommends nodejs \
    && rm -rf /var/lib/apt/lists/*
ARG BASE_PATH=/
ENV VITE_BASE_PATH=$BASE_PATH
WORKDIR /src
COPY . .
# publish also runs `npm ci && npm run build` into wwwroot.
# For this platform only: a portable publish carries the native libraries of Windows, macOS, Android and iOS too (web: 809 MB instead of 122).
ARG TARGETARCH
RUN dotnet publish BeeCoding/BeeCoding.csproj -c Release --os linux -a ${TARGETARCH:-amd64} --self-contained false -o /app
RUN dotnet publish BeeCoding.Judge/BeeCoding.Judge.csproj -c Release --os linux -a ${TARGETARCH:-amd64} --self-contained false -o /app-judge
RUN dotnet publish BeeCoding.Lsp/BeeCoding.Lsp.csproj -c Release --os linux -a ${TARGETARCH:-amd64} --self-contained false -o /app-lsp

# --- judge only: pulls jobs from Redis, compiles + runs untrusted code, sends the verdict back. No database, no keys. ---
# GCC 14 by name, as on the production server: noble's default (13) only warns where 14 rejects a C program, so verdicts would differ.
FROM mcr.microsoft.com/dotnet/runtime:10.0-noble AS judge
RUN apt-get update && apt-get install -y --no-install-recommends gcc-14 g++-14 bubblewrap util-linux \
    && rm -rf /var/lib/apt/lists/* \
    && ln -s gcc-14 /usr/bin/gcc && ln -s g++-14 /usr/bin/g++
WORKDIR /app
COPY --from=build /app-judge .
USER app
ENTRYPOINT ["dotnet", "BeeCoding.Judge.dll"]

# --- clangd node only: IntelliSense for the web app, which signs the student in and relays the editor here. No database, no keys. ---
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS lsp
# g++ brings the standard headers clangd reads; bubblewrap jails it (Lsp:Sandbox); util-linux gives prlimit
RUN apt-get update && apt-get install -y --no-install-recommends clangd-19 g++-14 bubblewrap util-linux \
    && rm -rf /var/lib/apt/lists/* \
    && ln -s clangd-19 /usr/bin/clangd && ln -s g++-14 /usr/bin/g++
WORKDIR /app
COPY --from=build /app-lsp .
USER app
EXPOSE 5100
ENTRYPOINT ["dotnet", "BeeCoding.Lsp.dll"]

# --- web without a compiler: use with Judge__Queue__Backend=redis and the judge image ---
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS web-slim
RUN mkdir /data && chown app:app /data
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080 \
    ConnectionStrings__Default="Data Source=/data/beecoding.db" \
    DataProtection__KeysPath=/data/keys
VOLUME /data
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "BeeCoding.dll"]

# --- default: web + judge in one process (must stay the LAST stage) ---
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS web
# util-linux gives prlimit, which the judge puts around the compiler
RUN apt-get update && apt-get install -y --no-install-recommends gcc-14 g++-14 bubblewrap util-linux \
    && rm -rf /var/lib/apt/lists/* \
    && ln -s gcc-14 /usr/bin/gcc && ln -s g++-14 /usr/bin/g++ \
    && mkdir /data && chown app:app /data
WORKDIR /app
COPY --from=build /app .
# /data = SQLite file + Data Protection keys: mount a volume there, the keys must survive restarts
ENV ASPNETCORE_URLS=http://+:8080 \
    ConnectionStrings__Default="Data Source=/data/beecoding.db" \
    DataProtection__KeysPath=/data/keys
VOLUME /data
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "BeeCoding.dll"]
