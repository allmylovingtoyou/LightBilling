FROM mcr.microsoft.com/dotnet/core/sdk:2.2 AS build
WORKDIR /src
COPY Api/ Api/
COPY Domain/ Domain/
COPY Db/ Db/
COPY DevelopData/ DevelopData/
COPY LightBilling/ LightBilling/
RUN dotnet publish LightBilling/LightBilling.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/core/aspnet:2.2
WORKDIR /app
COPY --from=build /app .
RUN mkdir -p logs && chown 10001 logs
USER 10001
ENTRYPOINT ["dotnet", "LightBilling.dll"]
