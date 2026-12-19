# Build a partir da raiz do repositório:
#   docker build -f src/Services/NotificationService/Dockerfile .

# ---------- build ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Primeiro só os arquivos de projeto: o restore fica em cache enquanto as dependências não mudarem.
COPY Directory.Build.props Directory.Packages.props ./
COPY src/BuildingBlocks/Contracts/Contracts.csproj src/BuildingBlocks/Contracts/
COPY src/Services/NotificationService/NotificationService.csproj src/Services/NotificationService/
COPY src/BuildingBlocks/Observability/Observability.csproj src/BuildingBlocks/Observability/
RUN dotnet restore src/Services/NotificationService/NotificationService.csproj

COPY src/BuildingBlocks/Observability/ src/BuildingBlocks/Observability/
COPY src/BuildingBlocks/Contracts/ src/BuildingBlocks/Contracts/
COPY src/Services/NotificationService/ src/Services/NotificationService/
RUN dotnet publish src/Services/NotificationService/NotificationService.csproj \
    -c Release -o /app/publish --no-restore -p:UseAppHost=false

# ---------- runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

# curl só para o health check do Docker Compose.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /app/publish .

# Usuário sem privilégios que já vem nas imagens do .NET.
USER $APP_UID
EXPOSE 8080

ENTRYPOINT ["dotnet", "NotificationService.dll"]
