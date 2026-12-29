FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY Ibcraft.Application/*.csproj Ibcraft.Application/
COPY Ibcraft.Core/*.csproj Ibcraft.Core/
COPY Ibcraft.DataAccess/*.csproj Ibcraft.DataAccess/
COPY Ibcraft.Infrastructure/*.csproj Ibcraft.Infrastructure/
COPY ibcraftservice/*.csproj ibcraftservice/
RUN dotnet restore ibcraftservice/ibcraft.API.csproj

COPY Ibcraft.Application/ Ibcraft.Application/
COPY Ibcraft.Core/ Ibcraft.Core/
COPY Ibcraft.DataAccess/ Ibcraft.DataAccess/
COPY Ibcraft.Infrastructure/ Ibcraft.Infrastructure/
COPY ibcraftservice/ ibcraftservice/
RUN dotnet publish ibcraftservice/ibcraft.API.csproj --no-restore -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
RUN mkdir -p /app/static && chown app:app /app/static
ENV ASPNETCORE_HTTP_PORTS=8080
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "ibcraft.API.dll"]
