FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Pos.Portal.Web.csproj ./
RUN dotnet restore Pos.Portal.Web.csproj

COPY . ./
RUN dotnet publish Pos.Portal.Web.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_HTTP_PORTS=8080 \
    POS_PORTAL_DATA_DIR=/data

RUN mkdir -p /data/releases && chmod -R 777 /data

COPY --from=build /app/publish ./

EXPOSE 8080
VOLUME ["/data"]

ENTRYPOINT ["dotnet", "Pos.Portal.Web.dll"]
