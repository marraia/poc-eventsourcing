# Contexto de build: raiz do repositório (docker compose cuida disso).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore em camada separada: só refaz quando algum .csproj muda.
COPY src/Payments.Domain/Payments.Domain.csproj src/Payments.Domain/
COPY src/Payments.Application/Payments.Application.csproj src/Payments.Application/
COPY src/Payments.Infrastructure/Payments.Infrastructure.csproj src/Payments.Infrastructure/
COPY src/Payments.Api/Payments.Api.csproj src/Payments.Api/
RUN dotnet restore src/Payments.Api/Payments.Api.csproj

COPY src/Payments.Domain/ src/Payments.Domain/
COPY src/Payments.Application/ src/Payments.Application/
COPY src/Payments.Infrastructure/ src/Payments.Infrastructure/
COPY src/Payments.Api/ src/Payments.Api/
RUN dotnet publish src/Payments.Api/Payments.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Payments.Api.dll"]
