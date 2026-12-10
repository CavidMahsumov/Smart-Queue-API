# --- Build ---
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY src/SmartQueue.Api/SmartQueue.Api.csproj SmartQueue.Api/
RUN dotnet restore SmartQueue.Api/SmartQueue.Api.csproj

COPY src/SmartQueue.Api/ SmartQueue.Api/
RUN dotnet publish SmartQueue.Api/SmartQueue.Api.csproj -c Release -o /app --no-restore

# --- Run ---
FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /app .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "SmartQueue.Api.dll"]
