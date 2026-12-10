# One image supplies runtime roles and explicit deployment/administration entry points.
FROM node:24-bookworm-slim AS node
FROM mcr.microsoft.com/dotnet/sdk:10.0.400 AS build
COPY --from=node /usr/local /usr/local
WORKDIR /source
COPY . .
RUN dotnet publish src/hosts/DERP.Host/DERP.Host.csproj -c Release -o /out/host --nologo \
 && dotnet publish src/hosts/DERP.Migrations/DERP.Migrations.csproj -c Release -o /out/migrations --nologo \
 && dotnet publish src/hosts/DERP.CLI/DERP.CLI.csproj -c Release -o /out/cli --nologo

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS runtime
USER root
RUN apt-get update && apt-get install -y --no-install-recommends curl tzdata \
 && rm -rf /var/lib/apt/lists/* \
 && mkdir /keys && chown 1654:1654 /keys
WORKDIR /app
COPY --from=build /out/host/ ./
COPY --from=build /out/migrations/ ./migrations/
COPY --from=build /out/cli/ ./cli/
ENV ASPNETCORE_URLS=http://0.0.0.0:8080 \
    DOTNET_ENVIRONMENT=Production \
    Runtime__DataProtection__KeyPath=/keys
USER 1654
ENTRYPOINT ["dotnet", "/app/derp-host.dll"]
CMD ["run", "--roles", "all"]
