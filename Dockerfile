# Etapa 1: Compilación y publicación del backend ASP.NET Core 8
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS compilacion
WORKDIR /src

COPY apigallera.csproj ./
RUN dotnet restore apigallera.csproj

COPY . ./
RUN dotnet publish apigallera.csproj -c Release -o /app/publicacion --no-restore

# Etapa 2: Imagen final ligera de ejecución
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS ejecucion
WORKDIR /app

# Escucha HTTP solo en la red privada interna del contenedor; en producción debe ir detrás del proxy TLS (Caddy) o con certificado Kestrel.
ENV ASPNETCORE_URLS=http://+:5269
ENV ASPNETCORE_ENVIRONMENT=Production
ENV Seguridad__ForzarHttps=true
ENV Seguridad__ExigirHttpsEnProduccion=true
ENV TZ=America/Lima

RUN mkdir -p /var/lib/apigallera/claves-proteccion && chown -R app:app /var/lib/apigallera

COPY --from=compilacion /app/publicacion .

USER app
EXPOSE 5269

ENTRYPOINT ["dotnet", "apigallera.dll"]
