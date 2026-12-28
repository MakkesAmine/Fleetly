# One image, three programs: the API, the migrator (runs once) and the GPS simulator.
# Build from the root of the repository: docker build -f api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0.405 AS build
WORKDIR /source
COPY .editorconfig global.json nuget.config Directory.Build.props Directory.Packages.props ./
COPY api/src/Fleetly.Domain/Fleetly.Domain.csproj api/src/Fleetly.Domain/packages.lock.json api/src/Fleetly.Domain/
COPY api/src/Fleetly.Infrastructure/Fleetly.Infrastructure.csproj api/src/Fleetly.Infrastructure/packages.lock.json api/src/Fleetly.Infrastructure/
COPY api/src/Fleetly.Api/Fleetly.Api.csproj api/src/Fleetly.Api/packages.lock.json api/src/Fleetly.Api/
COPY api/src/Fleetly.Migrator/Fleetly.Migrator.csproj api/src/Fleetly.Migrator/packages.lock.json api/src/Fleetly.Migrator/
COPY api/src/Fleetly.GpsSimulator/Fleetly.GpsSimulator.csproj api/src/Fleetly.GpsSimulator/packages.lock.json api/src/Fleetly.GpsSimulator/
RUN dotnet restore api/src/Fleetly.Migrator --locked-mode && dotnet restore api/src/Fleetly.GpsSimulator --locked-mode
COPY api/src api/src
RUN dotnet publish api/src/Fleetly.Api -c Release -o /out/api --no-restore \
 && dotnet publish api/src/Fleetly.Migrator -c Release -o /out/migrator --no-restore \
 && dotnet publish api/src/Fleetly.GpsSimulator -c Release -o /out/gps --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16
WORKDIR /app
COPY --from=build /out ./
# Empty folders that belong to the application user: the volumes of the secrets take their owner from here
RUN mkdir -p /run/fleetly/keys /run/fleetly/gps && chown -R $APP_UID /run/fleetly
USER $APP_UID
WORKDIR /app/api
EXPOSE 8080
ENTRYPOINT ["dotnet", "Fleetly.Api.dll"]
