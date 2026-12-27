# The image is pinned by its digest: the tag may be moved, the digest may not.
FROM mcr.microsoft.com/dotnet/sdk:10.0.301@sha256:ea8bde36c11b6e7eec2656d0e59101d4462f6bd630730f2c8201ed0572b295d5 AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ src/

RUN dotnet restore src/WorkflowManager.UI.Web/WorkflowManager.UI.Web.csproj
RUN dotnet publish src/WorkflowManager.UI.Web/WorkflowManager.UI.Web.csproj \
    --configuration Release \
    --no-restore \
    --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0.3@sha256:aec87aa74ddf129da573fa69f42f229a23c953a1c6fdecedea1aa6b1fe147d76 AS runtime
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

HEALTHCHECK --interval=30s --timeout=10s --start-period=20s --retries=3 \
    CMD ["dotnet", "WorkflowManager.UI.Web.dll", "--healthcheck"]

ENTRYPOINT ["dotnet", "WorkflowManager.UI.Web.dll"]
