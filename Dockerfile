FROM mcr.microsoft.com/dotnet/sdk:11.0@sha256:d50f6bd1a60bcc7a16eb0ea542e5663a7ddba5308a35f106c53e5c4465873831 AS build
WORKDIR /src
COPY Directory.Build.props NuGet.Config global.json LightBilling.sln ./
COPY Api/*.csproj Api/packages.lock.json Api/
COPY Domain/*.csproj Domain/packages.lock.json Domain/
COPY Db/*.csproj Db/packages.lock.json Db/
COPY DevelopData/*.csproj DevelopData/packages.lock.json DevelopData/
COPY LightBilling/*.csproj LightBilling/packages.lock.json LightBilling/
COPY NetworkUtils/*.csproj NetworkUtils/packages.lock.json NetworkUtils/
COPY LightBillingTests/*.csproj LightBillingTests/packages.lock.json LightBillingTests/
RUN dotnet restore LightBilling.sln --locked-mode
COPY Api/ Api/
COPY Domain/ Domain/
COPY Db/ Db/
COPY DevelopData/ DevelopData/
COPY LightBilling/ LightBilling/
COPY NetworkUtils/ NetworkUtils/
COPY LightBillingTests/ LightBillingTests/
RUN --network=none dotnet build LightBilling.sln -c Release --no-restore
RUN --network=none dotnet publish LightBilling/LightBilling.csproj -c Release --no-build -o /out

FROM mcr.microsoft.com/dotnet/aspnet:11.0@sha256:7307feb1b08419ff3d001b9f0280fbc090f5ec31f8de3caddac5b460e9e284a9
WORKDIR /app
COPY --from=build /out/ .
ENV ASPNETCORE_URLS=http://+:5000
RUN mkdir -p logs && chown "$APP_UID" logs
USER $APP_UID
ENTRYPOINT ["dotnet", "LightBilling.dll"]
