# The API. Builds for whatever machine runs it (x86 or ARM, e.g. Oracle's free Ampere servers).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
WORKDIR /src
COPY src/Franchise.Api/Franchise.Api.csproj src/Franchise.Api/
RUN dotnet restore src/Franchise.Api/Franchise.Api.csproj
COPY src/ src/
RUN dotnet publish src/Franchise.Api/Franchise.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Uploaded photos and 3D models live here; mount a volume so they survive updates.
RUN mkdir -p /data/uploads && chown -R $APP_UID /data
ENV ASPNETCORE_URLS=http://+:8080 \
    Storage__LocalPath=/data/uploads
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Franchise.Api.dll"]
