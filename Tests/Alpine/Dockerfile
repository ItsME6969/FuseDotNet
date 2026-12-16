ARG ALPINE_VERSION=3.23
FROM alpine:${ALPINE_VERSION} AS fuse

RUN apk add --no-cache fuse3-libs

FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine

WORKDIR /src
COPY --from=fuse /usr/lib/libfuse3.so.* /usr/lib/
COPY . .

RUN dotnet restore fuseDotNetTests/FuseDotNetTests.csproj -p:TargetFrameworks=net10.0
CMD ["dotnet", "run", "--project", "fuseDotNetTests/FuseDotNetTests.csproj", "-p:TargetFrameworks=net10.0", "--no-restore"]
