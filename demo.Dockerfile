# syntax=docker/dockerfile:1

# --------
# Stage 1: Build
# --------
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build-env

WORKDIR /app

# Copy everything
COPY . . 

RUN dotnet tool install -g dotnet-ef --version 8.0.10

RUN apt-get update && apt-get install -y --allow-unauthenticated libgdiplus

ENV PATH=$PATH:/root/.dotnet/tools

RUN dotnet restore API/API.csproj

# The EF migration history is over 300 MB of generated code, enough to exhaust the CI runner.
# Compile one project at a time, skip code analyzers and use the smaller workstation GC,
# because the compiler's default server GC trades memory for speed.
RUN DOTNET_gcServer=0 DOTNET_gcConcurrent=0 DOTNET_GCConserveMemory=5 \
    dotnet publish API/API.csproj -c Release -o /app/out --no-restore \
    --disable-build-servers -m:1 -p:UseSharedCompilation=false -p:RunAnalyzers=false

# --------
# Stage 2: Runtime
# --------
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime

WORKDIR /app

RUN apt-get update && apt-get install -y --allow-unauthenticated libgdiplus

# Set environment variables
ENV ASPNETCORE_URLS=http://+:5006
ENV redisConnectionString="redis:6379,abortConnect=false"
ENV MINIO_ENDPOINT="minio"
ENV MINIO_PORT=9000
ENV REDIS_HOST="redis"
ENV REDIS_PORT=6379 
ENV CLIENT_BASE_URL="http://164.90.142.68:3006"
ENV Environment="demo"

# Copy the built output from build-env
COPY --from=build-env /app/out .

EXPOSE ${CONTAINER_PORT:-5006}

# Run the app
ENTRYPOINT ["dotnet", "API.dll"]
