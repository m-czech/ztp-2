# Build context: repository root (see docker-compose.yml)
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY src/Notifications.Contracts/Notifications.Contracts.csproj src/Notifications.Contracts/
COPY src/Notifications.Core/Notifications.Core.csproj src/Notifications.Core/
COPY src/Notifications.Api/Notifications.Api.csproj src/Notifications.Api/
RUN dotnet restore src/Notifications.Api/Notifications.Api.csproj

COPY src/ src/
RUN dotnet publish src/Notifications.Api/Notifications.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Notifications.Api.dll"]
