FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY TinyVolt.DataAccess/TinyVolt.DataAccess.csproj TinyVolt.DataAccess/
COPY TinyVolt.Business/TinyVolt.Business.csproj TinyVolt.Business/
COPY TinyVolt.Api/TinyVolt.Api.csproj TinyVolt.Api/
RUN dotnet restore TinyVolt.Api/TinyVolt.Api.csproj
COPY TinyVolt.DataAccess/ TinyVolt.DataAccess/
COPY TinyVolt.Business/ TinyVolt.Business/
COPY TinyVolt.Api/ TinyVolt.Api/
RUN dotnet publish TinyVolt.Api/TinyVolt.Api.csproj -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
ENTRYPOINT ["sh", "-c", "export ASPNETCORE_URLS=http://0.0.0.0:${PORT:-8080}; exec dotnet TinyVolt.Api.dll"]
