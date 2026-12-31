# The billing program. Builds for whatever machine runs it (x86 or ARM).
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
WORKDIR /src
COPY src/NepalBilling/NepalBilling.csproj src/NepalBilling/
RUN dotnet restore src/NepalBilling/NepalBilling.csproj -a $TARGETARCH
COPY src/ src/
RUN dotnet publish src/NepalBilling/NepalBilling.csproj -c Release -a $TARGETARCH -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "NepalBilling.dll"]
