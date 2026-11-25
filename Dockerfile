# Etapa 1: Compilación y publicación del backend ASP.NET Core 8
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS compilacion
WORKDIR /src

COPY apigallera/apigallera.csproj apigallera/
RUN dotnet restore apigallera/apigallera.csproj

COPY apigallera/ apigallera/
RUN dotnet publish apigallera/apigallera.csproj -c Release -o /app/publicacion --no-restore

# Etapa 2: Imagen final ligera de ejecución
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS ejecucion
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:5269
ENV ASPNETCORE_ENVIRONMENT=Production
ENV TZ=America/Lima

RUN mkdir -p /var/lib/apigallera/claves-proteccion && chown -R app:app /var/lib/apigallera

COPY --from=compilacion /app/publicacion .

USER app
EXPOSE 5269

HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
  CMD curl -fsS http://localhost:5269/health || exit 1

ENTRYPOINT ["dotnet", "apigallera.dll"]
