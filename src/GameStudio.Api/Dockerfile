# Build context: the repository root, for example
#   docker build -f src/GameStudio.Api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy the project files and the central build configuration first, so the
# restore layer stays cached as long as the references do not change.
COPY Directory.Build.props Directory.Packages.props ./
COPY src/GameStudio.SharedKernel/GameStudio.SharedKernel.csproj src/GameStudio.SharedKernel/
COPY src/GameStudio.Domain/GameStudio.Domain.csproj src/GameStudio.Domain/
COPY src/GameStudio.Contracts/GameStudio.Contracts.csproj src/GameStudio.Contracts/
COPY src/GameStudio.Application/GameStudio.Application.csproj src/GameStudio.Application/
COPY src/GameStudio.Infrastructure/GameStudio.Infrastructure.csproj src/GameStudio.Infrastructure/
COPY src/GameStudio.Persistence/GameStudio.Persistence.csproj src/GameStudio.Persistence/
COPY src/GameStudio.Api/GameStudio.Api.csproj src/GameStudio.Api/
RUN dotnet restore src/GameStudio.Api/GameStudio.Api.csproj

# Copy the rest of the sources and publish the API with its references.
COPY . .
RUN dotnet publish src/GameStudio.Api/GameStudio.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "GameStudio.Api.dll"]
