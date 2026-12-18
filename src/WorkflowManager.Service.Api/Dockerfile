# The build stage restores and publishes; the runtime stage carries only the output.
FROM mcr.microsoft.com/dotnet/sdk:10.0.301 AS build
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

FROM mcr.microsoft.com/dotnet/aspnet:10.0.3 AS runtime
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
HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
    CMD ["dotnet", "WorkflowManager.Service.Api.dll", "--healthcheck"]

ENTRYPOINT ["dotnet", "WorkflowManager.Service.Api.dll"]
