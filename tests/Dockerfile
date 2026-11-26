# Runs the unit tests inside a container: docker compose --profile test run --rm tests
# Build context: repository root
FROM mcr.microsoft.com/dotnet/sdk:8.0
WORKDIR /src

COPY Directory.Build.props ./
COPY src/Notifications.Contracts/Notifications.Contracts.csproj src/Notifications.Contracts/
COPY src/Notifications.Core/Notifications.Core.csproj src/Notifications.Core/
COPY src/Notifications.Api/Notifications.Api.csproj src/Notifications.Api/
COPY tests/Notifications.Tests/Notifications.Tests.csproj tests/Notifications.Tests/
RUN dotnet restore tests/Notifications.Tests/Notifications.Tests.csproj

COPY src/ src/
COPY tests/ tests/
RUN dotnet build tests/Notifications.Tests/Notifications.Tests.csproj -c Release --no-restore

ENTRYPOINT ["dotnet", "test", "tests/Notifications.Tests/Notifications.Tests.csproj", "-c", "Release", "--no-build", "--logger", "console;verbosity=normal"]
