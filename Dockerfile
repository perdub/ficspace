# Build frontend assets (Tailwind CSS compiled into wwwroot/css/app.css)
FROM node:24-alpine AS assets
WORKDIR /web
COPY src/Ficspace/package.json ./
RUN npm install --no-audit --no-fund
COPY src/Ficspace/Styles ./Styles
COPY src/Ficspace/Pages ./Pages
COPY src/Ficspace/wwwroot ./wwwroot
RUN npm run build:css

# Build and publish .NET 11 app
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY Ficspace.slnx ./
COPY src/Ficspace/Ficspace.csproj src/Ficspace/
COPY tests/Ficspace.Tests/Ficspace.Tests.csproj tests/Ficspace.Tests/
RUN dotnet restore src/Ficspace/Ficspace.csproj
COPY src/Ficspace/ src/Ficspace/
COPY --from=assets /web/wwwroot/css/app.css src/Ficspace/wwwroot/css/app.css
RUN dotnet publish src/Ficspace/Ficspace.csproj -c Release -o /app/publish --no-restore

# Lightweight runtime image (no Node.js, non-root user)
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
RUN mkdir -p /app/data/uploads /app/data/media-cache && chown -R app:app /app/data
COPY --from=build --chown=app:app /app/publish ./
USER app
ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
ENV Ficspace__Storage__DataPath=/app/data
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=5s --start-period=15s --retries=3 \
  CMD curl -fsS http://localhost:8080/health || exit 1
ENTRYPOINT ["dotnet", "Ficspace.dll"]
