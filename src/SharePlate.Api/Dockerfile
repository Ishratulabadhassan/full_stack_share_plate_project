# Build from the REPOSITORY ROOT:
#   docker build -f src/SharePlate.Api/Dockerfile -t shareplate-api .
#   docker run -p 8080:8080 --env-file .env shareplate-api

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first (cached layer) using only project files
COPY Directory.Build.props ./
COPY src/SharePlate.Domain/SharePlate.Domain.csproj src/SharePlate.Domain/
COPY src/SharePlate.Application/SharePlate.Application.csproj src/SharePlate.Application/
COPY src/SharePlate.Infrastructure/SharePlate.Infrastructure.csproj src/SharePlate.Infrastructure/
COPY src/SharePlate.Api/SharePlate.Api.csproj src/SharePlate.Api/
RUN dotnet restore src/SharePlate.Api/SharePlate.Api.csproj

# Then the source
COPY src/SharePlate.Domain/ src/SharePlate.Domain/
COPY src/SharePlate.Application/ src/SharePlate.Application/
COPY src/SharePlate.Infrastructure/ src/SharePlate.Infrastructure/
COPY src/SharePlate.Api/ src/SharePlate.Api/
RUN dotnet publish src/SharePlate.Api/SharePlate.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "SharePlate.Api.dll"]
