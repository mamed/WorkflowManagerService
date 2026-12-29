# The build stage restores and publishes; the runtime stage carries only the output.
# The image is pinned by its digest: the tag may be moved, the digest may not.
# The pins are the ones of the CMS Phase 1 baseline (CMS-P1-TS-001 v3.3.6): the SDK
# 10.0.405 and the runtime 10.0.16, both on the Ubuntu 24.04 base.
FROM mcr.microsoft.com/dotnet/sdk:10.0.405@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60 AS build
WORKDIR /src

# The build configuration comes first, so a change of the versions does not invalidate
# the restored packages.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ src/

RUN dotnet restore src/WorkflowManager.Service.Api/WorkflowManager.Service.Api.csproj
RUN dotnet publish src/WorkflowManager.Service.Api/WorkflowManager.Service.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app

# The runtime base is Ubuntu 24.04 (noble), pinned by the digest of the
# multi-architecture manifest.
FROM mcr.microsoft.com/dotnet/aspnet:10.0.16@sha256:482bca7e7729e4a3231f67968b91a9ae167943e8d9f1c9b3e8f4ec0216c3afeb AS runtime
WORKDIR /app

# The service runs as a user that owns nothing it does not need.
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

# The probe asks the service whether it is ready to serve: a command that only proves
# that the runtime starts says nothing about the service.
HEALTHCHECK --interval=30s --timeout=10s --start-period=20s --retries=3 \
    CMD ["dotnet", "WorkflowManager.Service.Api.dll", "--healthcheck"]

ENTRYPOINT ["dotnet", "WorkflowManager.Service.Api.dll"]
