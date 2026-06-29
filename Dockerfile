FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY ["BaraaNootsWeb.csproj", "./"]
RUN dotnet restore "BaraaNootsWeb.csproj"

COPY . .
RUN dotnet publish "BaraaNootsWeb.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 10000

ENTRYPOINT ["sh", "-c", "dotnet BaraaNootsWeb.dll --urls http://0.0.0.0:${PORT:-10000}"]
