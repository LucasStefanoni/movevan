# Imagem da API MoveVan. Build a partir da raiz do repositório:
#   docker build -f src/Api/Dockerfile -t movevan-api .
# Também serve ao container de migração: `dotnet MoveVan.Api.dll migrar`.

FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY src/BuildingBlocks/MoveVan.BuildingBlocks/MoveVan.BuildingBlocks.csproj src/BuildingBlocks/MoveVan.BuildingBlocks/
COPY src/Api/MoveVan.Api/MoveVan.Api.csproj src/Api/MoveVan.Api/
RUN dotnet restore src/Api/MoveVan.Api/MoveVan.Api.csproj
COPY src/ src/
RUN dotnet publish src/Api/MoveVan.Api/MoveVan.Api.csproj -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final
WORKDIR /app
# Fuso só para logs legíveis; o backend continua gravando tudo em UTC.
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    TZ=America/Sao_Paulo
COPY --from=build /app .
# Usuário sem privilégios já existente na imagem oficial.
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "MoveVan.Api.dll"]
