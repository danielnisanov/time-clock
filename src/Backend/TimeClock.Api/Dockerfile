# Build context: repository root (see docker-compose.yml).

# Build stage. The SDK image version matches global.json.
FROM mcr.microsoft.com/dotnet/sdk:10.0.404-noble AS build
WORKDIR /repo
COPY global.json ./
COPY src/Backend/TimeClock.Api/TimeClock.Api.csproj src/Backend/TimeClock.Api/
RUN dotnet restore src/Backend/TimeClock.Api/TimeClock.Api.csproj
COPY src/Backend/TimeClock.Api/ src/Backend/TimeClock.Api/
RUN dotnet publish src/Backend/TimeClock.Api/TimeClock.Api.csproj -c Release -o /app --no-restore

# Runtime stage: Ubuntu 24.04 (Debian family). No Debian-based .NET 10 GA image exists; see
# DECISIONS.md, Decision 6. The base image already ships tzdata; it is installed explicitly
# anyway so this requirement does not depend on the base image's package list. The build
# fails if the Europe/Zurich zone file is missing, and the application also checks it at startup.
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-noble AS runtime
RUN apt-get update \
    && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends tzdata \
    && rm -rf /var/lib/apt/lists/* \
    && test -f /usr/share/zoneinfo/Europe/Zurich
WORKDIR /app
COPY --from=build /app ./
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "TimeClock.Api.dll"]
