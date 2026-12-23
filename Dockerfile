FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Sklad/Sklad.csproj ./
RUN dotnet restore Sklad.csproj
COPY Sklad/ ./
RUN dotnet publish Sklad.csproj -c Release --no-restore -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Sklad.dll"]
