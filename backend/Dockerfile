# The API. Builds for whatever machine runs it (x86 or ARM, e.g. Oracle's free Ampere servers).
# The SDK runs natively and cross-builds for the target machine, so ARM images build fast on x86 too.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
WORKDIR /src
COPY src/Franchise.Api/Franchise.Api.csproj src/Franchise.Api/
RUN dotnet restore src/Franchise.Api/Franchise.Api.csproj -a $TARGETARCH
COPY src/ src/
RUN dotnet publish src/Franchise.Api/Franchise.Api.csproj -c Release -a $TARGETARCH -o /app --no-restore && mkdir -p /data/uploads

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Uploaded photos and 3D models live here; mount a volume so they survive updates. 1654 is the image's non-root "app" user.
COPY --from=build --chown=1654:1654 /data /data
ENV ASPNETCORE_URLS=http://+:8080 \
    Storage__LocalPath=/data/uploads
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Franchise.Api.dll"]
