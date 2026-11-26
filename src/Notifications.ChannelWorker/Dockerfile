# Build context: repository root (see docker-compose.yml)
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY src/Notifications.Contracts/Notifications.Contracts.csproj src/Notifications.Contracts/
COPY src/Notifications.Core/Notifications.Core.csproj src/Notifications.Core/
COPY src/Notifications.ChannelWorker/Notifications.ChannelWorker.csproj src/Notifications.ChannelWorker/
RUN dotnet restore src/Notifications.ChannelWorker/Notifications.ChannelWorker.csproj

COPY src/ src/
RUN dotnet publish src/Notifications.ChannelWorker/Notifications.ChannelWorker.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/runtime:8.0 AS runtime
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "Notifications.ChannelWorker.dll"]
