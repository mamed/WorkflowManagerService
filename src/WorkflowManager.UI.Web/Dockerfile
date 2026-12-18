FROM mcr.microsoft.com/dotnet/sdk:10.0.301 AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ src/

RUN dotnet restore src/WorkflowManager.UI.Web/WorkflowManager.UI.Web.csproj
RUN dotnet publish src/WorkflowManager.UI.Web/WorkflowManager.UI.Web.csproj \
    --configuration Release \
    --no-restore \
    --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0.3 AS runtime
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_gcServer=1 \
    HOME=/tmp

EXPOSE 8080

COPY --from=build /app ./

# The development settings carry a local placeholder credential; an image that runs in
# production has no use for them.
RUN rm -f /app/appsettings.Development.json

# The service runs as an unprivileged user that owns nothing of the image.
USER 1000

ENTRYPOINT ["dotnet", "WorkflowManager.UI.Web.dll"]
