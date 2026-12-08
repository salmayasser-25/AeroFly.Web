# Build stage
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY ["AeroFly.Web/AeroFly.Web.csproj", "AeroFly.Web/"]
RUN dotnet restore "AeroFly.Web/AeroFly.Web.csproj"

COPY ["AeroFly.Web/", "AeroFly.Web/"]
WORKDIR "/src/AeroFly.Web"
RUN dotnet publish "AeroFly.Web.csproj" -c Release -o /app/publish --no-restore

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

# Install fontconfig for QuestPDF Skia text rendering and curl for container health checks
RUN apt-get update && \
    apt-get install -y --no-install-recommends fontconfig curl && \
    rm -rf /var/lib/apt/lists/*

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_EnableDiagnostics=0

EXPOSE 8080

COPY --from=build /app/publish .

# Run as non-root built-in .NET 8 app user
USER app

HEALTHCHECK --interval=30s --timeout=5s --start-period=15s --retries=3 \
    CMD curl -f http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "AeroFly.Web.dll"]