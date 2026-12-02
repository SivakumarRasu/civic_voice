FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /source

ARG PROJECT_PATH

COPY . .

RUN dotnet restore "$PROJECT_PATH"

RUN dotnet publish "$PROJECT_PATH" \
    -c Release \
    --no-restore \
    -o /app/publish \
    /p:UseAppHost=false

# Automatically identify the application assembly
RUN ASSEMBLY_NAME="$(dotnet msbuild "$PROJECT_PATH" -getProperty:AssemblyName)" && \
    test -f "/app/publish/${ASSEMBLY_NAME}.dll" && \
    printf '#!/bin/sh\nexec dotnet "/app/%s.dll" "$@"\n' "$ASSEMBLY_NAME" \
    > /app/publish/start.sh && \
    chmod +x /app/publish/start.sh

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_HTTP_PORTS=8080

EXPOSE 8080

USER $APP_UID

ENTRYPOINT ["/app/start.sh"]