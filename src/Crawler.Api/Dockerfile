# Build context: the repository root (docker build -f src/Crawler.Api/Dockerfile .)

# --- build: restore and publish the API ---
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY dotnet-tools.json ./
COPY src/Crawler.Api/Crawler.Api.csproj src/Crawler.Api/
COPY src/Crawler.Domain/Crawler.Domain.csproj src/Crawler.Domain/
COPY src/Crawler.Dtos/Crawler.Dtos.csproj src/Crawler.Dtos/
COPY src/Crawler.Repositories/Crawler.Repositories.csproj src/Crawler.Repositories/
COPY src/Crawler.Services/Crawler.Services.csproj src/Crawler.Services/
RUN dotnet restore src/Crawler.Api/Crawler.Api.csproj

COPY src/ src/
RUN dotnet publish src/Crawler.Api/Crawler.Api.csproj -c Release -o /app/publish --no-restore

# --- migrations bundle: one executable that applies the EF Core migrations ---
FROM build AS migrations-bundle
RUN dotnet tool restore
# Program.cs requires a connection string to build the host; the real one is passed when the bundle runs.
ENV ConnectionStrings__CrawlerDb="Server=unused;Database=unused"
RUN dotnet ef migrations bundle \
    --project src/Crawler.Repositories \
    --startup-project src/Crawler.Api \
    --configuration Release \
    --output /app/efbundle

# --- migrator: runs the bundle against the database, then exits ---
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS migrator
WORKDIR /app
COPY --from=migrations-bundle /app/efbundle .
USER $APP_UID
ENTRYPOINT ["/bin/sh", "-c", "./efbundle --connection \"$ConnectionStrings__CrawlerDb\""]

# --- api: the default target ---
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app
COPY --from=build /app/publish .
RUN mkdir logs && chown $APP_UID logs
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Crawler.Api.dll"]
